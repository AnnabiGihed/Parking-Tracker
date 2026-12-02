using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Startup;
using Pivot.Framework.Infrastructure.Abstraction.Outbox.Retry;

namespace ParkingTracker.RefreshJobs.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the composition of <see cref="RefreshJobsHostExtensions"/>, on the services only, never on a running
///              host: the start-up work is registered before the Hangfire server and the outbox drain, so it ends before either
///              starts; the failure event of the outbox is off; and a host without a connection string refuses to be built.
/// </summary>
public sealed class RefreshJobsHostExtensionsTests
{
	#region Constants
	/// <summary>
	/// A connection string that is never opened.
	/// </summary>
	private const string ConnectionString = "Host=localhost;Database=parkingdata;Username=pt_jobs;Password=unused";
	#endregion

	#region AddRefreshJobs Tests
	/// <summary>
	/// Verifies that the start-up work is registered before the Hangfire server and before the outbox drain.
	/// </summary>
	[Fact]
	public void AddRefreshJobs_ShouldStartTheStartUpWorkBeforeHangfireAndTheDrain()
	{
		var builder = NewBuilder();

		_ = builder.AddRefreshJobs();

		var hosted = builder.Services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService)).ToList();
		var startUp = hosted.FindIndex(descriptor => descriptor.ImplementationType == typeof(StartupWorkService));
		var hangfire = hosted.FindIndex(descriptor => string.Equals(descriptor.ImplementationFactory?.Method.DeclaringType?.Assembly.GetName().Name, "Hangfire.NetCore", StringComparison.Ordinal));
		var drain = hosted.FindIndex(descriptor => descriptor.ImplementationType is { IsGenericType: true } type && string.Equals(type.GetGenericTypeDefinition().Name, "OutboxPublisherService`1", StringComparison.Ordinal));
		startUp.Should().BeGreaterThanOrEqualTo(0);
		hangfire.Should().BeGreaterThan(startUp);
		drain.Should().BeGreaterThan(startUp);
	}

	/// <summary>
	/// Verifies that the outbox failure event is off and the retry count is the one of the decision record.
	/// </summary>
	[Fact]
	public void AddRefreshJobs_ShouldSwitchOffTheOutboxFailureEvent()
	{
		var builder = NewBuilder();
		_ = builder.AddRefreshJobs();
		using var provider = builder.Services.BuildServiceProvider();

		var retry = provider.GetRequiredService<IOptions<OutboxRetryOptions>>().Value;

		retry.EmitFailureEvent.Should().BeFalse();
		retry.MaxRetryCount.Should().Be(5);
	}

	/// <summary>
	/// Verifies that a host without a connection string refuses to be built.
	/// </summary>
	[Fact]
	public void AddRefreshJobs_WithoutAConnectionString_ShouldThrow()
	{
		var builder = Host.CreateApplicationBuilder();

		var act = () => builder.AddRefreshJobs();

		act.Should().Throw<InvalidOperationException>().WithMessage("*ParkingData*");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a host builder with a connection string.
	/// </summary>
	/// <returns>The builder.</returns>
	private static HostApplicationBuilder NewBuilder()
	{
		var builder = Host.CreateApplicationBuilder();
		_ = builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["ConnectionStrings:ParkingData"] = ConnectionString });
		return builder;
	}
	#endregion
}
