using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.DataSources.Abstractions;
using ParkingTracker.Application.Features.DataSources.Behaviors;
using ParkingTracker.Application.Features.DataSources.Services;
using ParkingTracker.Application.Features.Sectors.Queries.GetMailles;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;

namespace ParkingTracker.Application.Tests.Features.DataSources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="DataSourceFallbackBehavior{TRequest, TResponse}"/> (architecture 5.9): each mode with a handler that
///              succeeds or whose ports record ParkingApi.Stale or ParkingApi.Unavailable. The whole handler is rerun on upstream, never
///              mixed with the API, only for those two codes and only in the fallback mode; the log tells what happened.
/// </summary>
public sealed class DataSourceFallbackBehaviorTests
{
	#region Test Infrastructure
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Everything a test needs: the fallback behavior, the choice and the log it works with, and a handler that records where it ran.
	/// </summary>
	private sealed class Rig
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Rig"/> class.
		/// </summary>
		/// <param name="mode">The data source mode in force.</param>
		public Rig(DataSourceMode mode)
		{
			var config = Substitute.For<IClientConfigProvider>();
			config.Current.Returns(ClientConfigSnapshot.Default with { Mode = mode });
			Behavior = new DataSourceFallbackBehavior<GetMaillesQuery, string>(Choice, config, Log, NullLogger<DataSourceFallbackBehavior<GetMaillesQuery, string>>.Instance);
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the choice shared with the ports.
		/// </summary>
		public DataSourceChoice Choice { get; } = new();

		/// <summary>
		/// Gets the log.
		/// </summary>
		public DataSourceLog Log { get; } = new();

		/// <summary>
		/// Gets the behavior under test.
		/// </summary>
		public DataSourceFallbackBehavior<GetMaillesQuery, string> Behavior { get; }

		/// <summary>
		/// Gets the paths the handler ran on, in order.
		/// </summary>
		public List<DataSourcePath> Runs { get; } = [];
		#endregion

		#region Public Methods
		/// <summary>
		/// Runs the behavior over a handler that fails on the API with the given code and succeeds on upstream.
		/// </summary>
		/// <param name="apiFailure">The code the API port records, or <see langword="null"/> for none.</param>
		/// <returns>The response of the pipeline.</returns>
		public Task<string> RunAsync(string? apiFailure)
		{
			return Behavior.Handle(new GetMaillesQuery("21004"), _ =>
			{
				var attempt = Choice.Current!;
				Runs.Add(attempt.Path);
				if (attempt.Path == DataSourcePath.Api && apiFailure is not null)
				{
					attempt.RecordFailure(apiFailure);
					return Task.FromResult("api-partial");
				}

				return Task.FromResult(attempt.Path == DataSourcePath.Api ? "api" : "upstream");
			}, CancellationToken.None);
		}
		#endregion
	}
	#endregion

	#region Mode Tests
	/// <summary>
	/// Verifies that in Upstream mode the handler runs once, on upstream, and the API is never used.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_InUpstreamMode_ShouldRunOnceOnUpstream()
	{
		var rig = new Rig(DataSourceMode.Upstream);

		var response = await rig.RunAsync("ParkingApi.Unavailable");

		response.Should().Be("upstream");
		rig.Runs.Should().Equal(DataSourcePath.Upstream);
		rig.Log.Entries.Should().Equal("upstream");
	}

	/// <summary>
	/// Verifies that on a success the API answer is returned after one run, in the API and fallback modes.
	/// </summary>
	/// <param name="mode">The mode.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(DataSourceMode.Api)]
	[InlineData(DataSourceMode.ApiWithUpstreamFallback)]
	public async Task Handle_WhenTheApiSucceeds_ShouldReturnItsAnswerAfterOneRun(DataSourceMode mode)
	{
		var rig = new Rig(mode);

		var response = await rig.RunAsync(null);

		response.Should().Be("api");
		rig.Runs.Should().Equal(DataSourcePath.Api);
		rig.Log.Entries.Should().Equal("api");
	}

	/// <summary>
	/// Verifies that in the fallback mode a Stale or Unavailable failure reruns the whole handler on upstream and returns only its answer.
	/// </summary>
	/// <param name="code">The code recorded by the API port.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("ParkingApi.Stale")]
	[InlineData("ParkingApi.Unavailable")]
	public async Task Handle_InFallbackMode_WhenTheApiFails_ShouldRerunTheWholeHandlerOnUpstream(string code)
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);

		var response = await rig.RunAsync(code);

		response.Should().Be("upstream");
		rig.Runs.Should().Equal(DataSourcePath.Api, DataSourcePath.Upstream);
		rig.Log.Entries.Should().Equal($"fallback {code}", "upstream");
	}

	/// <summary>
	/// Verifies that in the fallback mode the log lists the upstream run after the fallback entry, once per distinct code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_InFallbackMode_WhenSeveralPortsFail_ShouldLogEachCodeOnce()
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);

		var response = await rig.Behavior.Handle(new GetMaillesQuery("21004"), _ =>
		{
			var attempt = rig.Choice.Current!;
			if (attempt.Path == DataSourcePath.Api)
			{
				attempt.RecordFailure("ParkingApi.Stale");
				attempt.RecordFailure("ParkingApi.Stale");
				attempt.RecordFailure("ParkingApi.Unavailable");
			}

			return Task.FromResult("done");
		}, CancellationToken.None);

		response.Should().Be("done");
		rig.Log.Entries.Should().Equal("fallback ParkingApi.Stale,ParkingApi.Unavailable", "upstream");
	}

	/// <summary>
	/// Verifies that in the API mode a failure is not rerun: the answer of the API run is returned and the failure is logged.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_InApiMode_WhenTheApiFails_ShouldNotFallBack()
	{
		var rig = new Rig(DataSourceMode.Api);

		var response = await rig.RunAsync("ParkingApi.Unavailable");

		response.Should().Be("api-partial");
		rig.Runs.Should().Equal(DataSourcePath.Api);
		rig.Log.Entries.Should().Equal("api-failed ParkingApi.Unavailable");
	}

	/// <summary>
	/// Verifies that the attempt of the run ends with the run, so the next request starts clean.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_AfterTheRun_ShouldLeaveNoAttemptBehind()
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);

		await rig.RunAsync("ParkingApi.Stale");

		rig.Choice.Current.Should().BeNull();
	}
	#endregion

	#region Pass-Through Tests
	/// <summary>
	/// Verifies that a request that is not one of the five decisions passes straight through, with no attempt and no log entry.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ForAnotherRequest_ShouldPassThrough()
	{
		var choice = new DataSourceChoice();
		var log = new DataSourceLog();
		var config = Substitute.For<IClientConfigProvider>();
		config.Current.Returns(ClientConfigSnapshot.Default with { Mode = DataSourceMode.Api });
		var behavior = new DataSourceFallbackBehavior<string, string>(choice, config, log, NullLogger<DataSourceFallbackBehavior<string, string>>.Instance);
		DataSourceAttempt? seen = null;

		var response = await behavior.Handle("hello", _ =>
		{
			seen = choice.Current;
			return Task.FromResult("ok");
		}, CancellationToken.None);

		response.Should().Be("ok");
		seen.Should().BeNull();
		log.Entries.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a decision started inside another decision follows the outer one: it neither opens an attempt nor logs.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_InsideAnotherDecision_ShouldFollowTheOuterAttempt()
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);
		using var outer = rig.Choice.Begin(DataSourcePath.Upstream);

		var response = await rig.RunAsync("ParkingApi.Stale");

		response.Should().Be("upstream");
		rig.Runs.Should().Equal(DataSourcePath.Upstream);
		rig.Log.Entries.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the decision query types all count as decisions.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ForADecideSpotQuery_ShouldChooseTheSource()
	{
		var choice = new DataSourceChoice();
		var log = new DataSourceLog();
		var config = Substitute.For<IClientConfigProvider>();
		config.Current.Returns(ClientConfigSnapshot.Default);
		var behavior = new DataSourceFallbackBehavior<DecideSpotQuery, string>(choice, config, log, NullLogger<DataSourceFallbackBehavior<DecideSpotQuery, string>>.Instance);

		await behavior.Handle(new DecideSpotQuery(50.8, 4.3, null), _ => Task.FromResult("x"), CancellationToken.None);

		log.Entries.Should().Equal("upstream");
	}
	#endregion

	#region Guard Tests
	/// <summary>
	/// Verifies that missing arguments are rejected.
	/// </summary>
	[Fact]
	public void Constructor_WithAMissingArgument_ShouldThrow()
	{
		var config = Substitute.For<IClientConfigProvider>();
		var choice = new DataSourceChoice();
		var log = new DataSourceLog();
		var logger = NullLogger<DataSourceFallbackBehavior<GetMaillesQuery, string>>.Instance;

		var noChoice = () => new DataSourceFallbackBehavior<GetMaillesQuery, string>(null!, config, log, logger); // null on purpose: proves the guard clause rejects it
		var noConfig = () => new DataSourceFallbackBehavior<GetMaillesQuery, string>(choice, null!, log, logger); // null on purpose: proves the guard clause rejects it
		var noLog = () => new DataSourceFallbackBehavior<GetMaillesQuery, string>(choice, config, null!, logger); // null on purpose: proves the guard clause rejects it
		var noLogger = () => new DataSourceFallbackBehavior<GetMaillesQuery, string>(choice, config, log, null!); // null on purpose: proves the guard clause rejects it

		noChoice.Should().Throw<ArgumentNullException>();
		noConfig.Should().Throw<ArgumentNullException>();
		noLog.Should().Throw<ArgumentNullException>();
		noLogger.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
