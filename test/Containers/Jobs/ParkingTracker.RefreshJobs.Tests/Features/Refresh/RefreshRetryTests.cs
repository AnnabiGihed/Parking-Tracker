using System.Net;
using System.Reflection;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.StartRefreshRun;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.Cleanup;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the retry rules of the refresh jobs (ADR-0013) through the real host and a real database: a retry of the
///              latest failed run is the next attempt of the same day and job, a run can be retried once, a succeeded or a running run
///              is not retried or started again, the job runner raises the retry exception only for a transient step, and the jobs carry
///              the retry and concurrency attributes of the architecture.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class RefreshRetryTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRetryTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public RefreshRetryTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Start Tests
	/// <summary>
	/// Verifies that a retry of the latest failed run is attempt two of the same day and job.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_RetryOfTheLatestFailedRun_ShouldStartAttemptTwoWithTheSameDateAndJob()
	{
		await using var host = await PipelineHost.StartAsync(server, FailingChargers());
		var firstId = Guid.Empty;
		_ = await host.RunRegionAsync(null, id => firstId = id);

		var retry = await host.RunRegionAsync(firstId);

		retry.Value.Attempt.Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM refresh_runs WHERE \"Attempt\" = 2 AND \"Job\" = 'Daily' AND \"ScheduledForDate\" = (SELECT \"ScheduledForDate\" FROM refresh_runs WHERE \"Attempt\" = 1)")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that the same run cannot be retried twice: the second retry finds a newer run.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_RetryingTheSameRunTwice_ShouldRefuseTheSecond()
	{
		await using var host = await PipelineHost.StartAsync(server, FailingChargers());
		var firstId = Guid.Empty;
		_ = await host.RunRegionAsync(null, id => firstId = id);
		_ = await host.RunRegionAsync(firstId);

		var second = await host.RunRegionAsync(firstId);

		second.IsFailure.Should().BeTrue();
		second.Error.Should().Be(PublicationErrors.RetrySuperseded);
		(await host.CountAsync("SELECT count(*) FROM refresh_runs")).Should().Be(2);
	}

	/// <summary>
	/// Verifies that a run that succeeded is not retried.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_RetryOfASucceededRun_ShouldRefuse()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());
		var firstId = Guid.Empty;
		var first = await host.RunRegionAsync(null, id => firstId = id);

		var retry = await host.RunRegionAsync(firstId);

		first.Value.Status.Should().Be(RunStatus.Succeeded);
		retry.IsFailure.Should().BeTrue();
		(await host.CountAsync("SELECT count(*) FROM refresh_runs")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that a job that has a run still running is not started again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WhileARunIsRunning_ShouldRefuse()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());
		using (var scope = host.Services.CreateScope())
		{
			var started = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new StartRefreshRunCommand(AreaCode.RegionValue, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), null));
			started.IsSuccess.Should().BeTrue();
		}

		var second = await host.RunRegionAsync();

		second.IsFailure.Should().BeTrue();
		second.Error.Should().Be(PublicationErrors.AlreadyRunning);
	}
	#endregion

	#region Runner Tests
	/// <summary>
	/// Verifies that a step that failed with a transient code makes the runner throw the exception that Hangfire retries.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Runner_OnATransientStep_ShouldThrowTransientRefreshFailureException()
	{
		await using var host = await PipelineHost.StartAsync(server, FailingChargers());
		var runner = host.Services.GetRequiredService<RefreshJobRunner>();

		var act = async () => await runner.RunAsync(RefreshPlan.Region, null, CancellationToken.None).ConfigureAwait(false);

		_ = await act.Should().ThrowAsync<TransientRefreshFailureException>();
	}

	/// <summary>
	/// Verifies that a step that failed with a code that retrying cannot fix returns without throwing, so Hangfire does not retry.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Runner_OnlyNonTransientSteps_ShouldReturn()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers").Status("chargers", 0, HttpStatusCode.NotFound);
		await using var host = await PipelineHost.StartAsync(server, upstream);
		var runner = host.Services.GetRequiredService<RefreshJobRunner>();

		await runner.RunAsync(RefreshPlan.Region, null, CancellationToken.None);

		(await host.CountAsync("SELECT count(*) FROM refresh_runs WHERE \"Status\" = 'Failed'")).Should().Be(1);
	}
	#endregion

	#region Attribute Tests
	/// <summary>
	/// Verifies the retry and the concurrency attributes of the jobs. The attributes are read as metadata: creating a Hangfire attribute
	/// binds its static logger, which would outlive the host of another test.
	/// </summary>
	[Fact]
	public void Jobs_ShouldCarryTheirRetryAndConcurrencyAttributes()
	{
		var region = Named(typeof(RegionRefreshJob), nameof(AutomaticRetryAttribute));
		var roadworks = Named(typeof(RoadworksRefreshJob), nameof(AutomaticRetryAttribute));
		var cleanup = Named(typeof(SnapshotCleanupJob), nameof(AutomaticRetryAttribute));

		NamedValue<int>(region, nameof(AutomaticRetryAttribute.Attempts)).Should().Be(3);
		NamedList<int>(region, nameof(AutomaticRetryAttribute.DelaysInSeconds)).Should().Equal(300, 900, 3600);
		NamedList<Type>(region, nameof(AutomaticRetryAttribute.OnlyOn)).Should().Equal(typeof(TransientRefreshFailureException));
		NamedValue<int>(roadworks, nameof(AutomaticRetryAttribute.Attempts)).Should().Be(1);
		NamedList<int>(roadworks, nameof(AutomaticRetryAttribute.DelaysInSeconds)).Should().Equal(300);
		NamedList<Type>(roadworks, nameof(AutomaticRetryAttribute.OnlyOn)).Should().Equal(typeof(TransientRefreshFailureException));
		NamedValue<int>(cleanup, nameof(AutomaticRetryAttribute.Attempts)).Should().Be(0);
		NamedOrNull(typeof(RegionRefreshJob), nameof(DisableConcurrentExecutionAttribute)).Should().NotBeNull();
		NamedOrNull(typeof(RoadworksRefreshJob), nameof(DisableConcurrentExecutionAttribute)).Should().NotBeNull();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds the data of an attribute on a type without creating the attribute.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="name">The name of the attribute type.</param>
	/// <returns>The data, or <see langword="null"/>.</returns>
	private static CustomAttributeData? NamedOrNull(Type type, string name)
	{
		return type.CustomAttributes.FirstOrDefault(data => string.Equals(data.AttributeType.Name, name, StringComparison.Ordinal));
	}

	/// <summary>
	/// Finds the data of an attribute that must be there.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="name">The name of the attribute type.</param>
	/// <returns>The data.</returns>
	private static CustomAttributeData Named(Type type, string name) => NamedOrNull(type, name) ?? throw new InvalidOperationException($"{type.Name} has no {name}.");

	/// <summary>
	/// Reads a named value of an attribute.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="data">The attribute data.</param>
	/// <param name="property">The name of the property.</param>
	/// <returns>The value.</returns>
	private static T NamedValue<T>(CustomAttributeData data, string property)
	{
		return (T)data.NamedArguments.Single(argument => string.Equals(argument.MemberName, property, StringComparison.Ordinal)).TypedValue.Value!;
	}

	/// <summary>
	/// Reads a named array value of an attribute.
	/// </summary>
	/// <typeparam name="T">The type of the elements.</typeparam>
	/// <param name="data">The attribute data.</param>
	/// <param name="property">The name of the property.</param>
	/// <returns>The elements.</returns>
	private static List<T> NamedList<T>(CustomAttributeData data, string property)
	{
		var items = (IReadOnlyCollection<CustomAttributeTypedArgument>)data.NamedArguments.Single(argument => string.Equals(argument.MemberName, property, StringComparison.Ordinal)).TypedValue.Value!;
		return [.. items.Select(item => (T)item.Value!)];
	}

	/// <summary>
	/// Records the region with a chargers layer that answers 500.
	/// </summary>
	/// <returns>The recorded upstream.</returns>
	private static RecordedUpstreamHandler FailingChargers()
	{
		return new RecordedUpstreamHandler().WithRegion().Forget("chargers").Status("chargers", 0, HttpStatusCode.InternalServerError);
	}
	#endregion
}
