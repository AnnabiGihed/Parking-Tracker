using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.DataSources.Abstractions;
using ParkingTracker.Application.Features.DataSources.Services;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Infrastructure.Features.DataSources;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Tests.Features.DataSources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of the mode-switching source clients and of their rule (<see cref="DataSourceRouter"/>): each data source mode against a
///              success, a stale answer and an unavailable answer of the API. Inside a decision the path is the one the decision chose and
///              the two failures are recorded on it, so that the whole decision can be made again on upstream and never mixes the two;
///              outside a decision <c>ApiWithUpstreamFallback</c> falls back for one call. No other failure causes a fallback, an earlier
///              answer is never given and the maille options always come from upstream.
/// </summary>
public sealed class DataSourceRoutingTests
{
	#region Constants
	/// <summary>
	/// A failure code that is neither stale nor unavailable.
	/// </summary>
	private const string OtherCode = "Other.Failure";
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// A box in Brussels.
	/// </summary>
	private static readonly GeoBox Box = new(50.82, 4.36, 50.83, 4.37);

	/// <summary>
	/// The surface the upstream client answers with.
	/// </summary>
	private static readonly ZoneSurface UpstreamZone = new("upstream", "Rue", "Straat", "IXELLES", 1, null, new SurfaceShape([]));

	/// <summary>
	/// The surface the API client answers with.
	/// </summary>
	private static readonly ZoneSurface ApiZone = new("api", "Rue", "Straat", "IXELLES", 1, null, new SurfaceShape([]));

	/// <summary>
	/// Builds the two clients behind a port and the router over a default configuration.
	/// </summary>
	/// <typeparam name="TPort">The port.</typeparam>
	/// <returns>The upstream client, the API client, the choice and the router.</returns>
	private static (TPort Upstream, TPort Api, DataSourceChoice Choice, DataSourceRouter Router) Ports<TPort>()
		where TPort : class
	{
		var choice = new DataSourceChoice();
		var router = new DataSourceRouter(new DefaultClientConfigProvider(), choice, new DataSourceLog(), NullLogger<DataSourceRouter>.Instance);
		return (Substitute.For<TPort>(), Substitute.For<TPort>(), choice, router);
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Everything a test needs: the clients behind the port, the choice, the log and the configuration.
	/// </summary>
	private sealed class Rig
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Rig"/> class.
		/// </summary>
		/// <param name="mode">The data source mode of the configuration.</param>
		public Rig(DataSourceMode mode)
		{
			Config = new DefaultClientConfigProvider(ClientConfigSnapshot.Default with { Mode = mode });
			Choice = new DataSourceChoice();
			Log = new DataSourceLog();
			Upstream.GetZonesAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<ZoneSurface>>([UpstreamZone]));
			Api.GetZonesAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<ZoneSurface>>([ApiZone]));
			Client = new ModeSwitchingParkingBrusselsClient(Upstream, Api, new DataSourceRouter(Config, Choice, Log, NullLogger<DataSourceRouter>.Instance));
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the client of the upstream services.
		/// </summary>
		public IParkingBrusselsClient Upstream { get; } = Substitute.For<IParkingBrusselsClient>();

		/// <summary>
		/// Gets the client of the API.
		/// </summary>
		public IParkingBrusselsClient Api { get; } = Substitute.For<IParkingBrusselsClient>();

		/// <summary>
		/// Gets the configuration.
		/// </summary>
		public DefaultClientConfigProvider Config { get; }

		/// <summary>
		/// Gets the choice of the decision.
		/// </summary>
		public DataSourceChoice Choice { get; }

		/// <summary>
		/// Gets the log of which path answered.
		/// </summary>
		public DataSourceLog Log { get; }

		/// <summary>
		/// Gets the client under test.
		/// </summary>
		public ModeSwitchingParkingBrusselsClient Client { get; }
		#endregion

		#region Public Methods
		/// <summary>
		/// Makes the API client fail.
		/// </summary>
		/// <param name="code">The code of the failure.</param>
		public void ApiFails(string code)
		{
			Api.GetZonesAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<ZoneSurface>>(new Error(code, "down")));
		}

		/// <summary>
		/// Reads the zones through the client under test.
		/// </summary>
		/// <returns>A task with the result.</returns>
		public Task<Result<IReadOnlyList<ZoneSurface>>> ZonesAsync() => Client.GetZonesAsync(Box, CancellationToken.None);
		#endregion
	}
	#endregion

	#region Inside A Decision Tests
	/// <summary>
	/// Verifies that a decision on the upstream path reads upstream only, whatever the mode.
	/// </summary>
	/// <param name="mode">The mode.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(DataSourceMode.Upstream)]
	[InlineData(DataSourceMode.ApiWithUpstreamFallback)]
	[InlineData(DataSourceMode.Api)]
	public async Task GetZonesAsync_OnTheUpstreamPath_ShouldReadUpstreamOnly(DataSourceMode mode)
	{
		var rig = new Rig(mode);
		using var attempt = rig.Choice.Begin(DataSourcePath.Upstream);

		var result = await rig.ZonesAsync();

		result.Value.Should().ContainSingle().Which.Should().Be(UpstreamZone);
		await rig.Api.DidNotReceiveWithAnyArgs().GetZonesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that a decision on the API path reads the API only and records nothing when it answers.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_OnTheApiPathWhenTheApiAnswers_ShouldReadTheApiOnly()
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);
		using var attempt = rig.Choice.Begin(DataSourcePath.Api);

		var result = await rig.ZonesAsync();

		result.Value.Should().ContainSingle().Which.Should().Be(ApiZone);
		attempt.HasFailed.Should().BeFalse();
		await rig.Upstream.DidNotReceiveWithAnyArgs().GetZonesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that on the API path a stale or unavailable answer is recorded on the decision and returned as it is: no mixing with upstream
	/// within the run, never an earlier answer and never a success.
	/// </summary>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(ParkingApiFailures.StaleCode)]
	[InlineData(ParkingApiFailures.UnavailableCode)]
	public async Task GetZonesAsync_OnTheApiPathWhenTheApiFails_ShouldRecordTheFailureAndReturnIt(string code)
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);
		rig.ApiFails(code);
		using var attempt = rig.Choice.Begin(DataSourcePath.Api);

		var result = await rig.ZonesAsync();

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(code);
		attempt.Failures.Should().Equal(code);
		await rig.Upstream.DidNotReceiveWithAnyArgs().GetZonesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that once a port of the decision failed on the API, the next port call returns that failure without calling the API, so a
	/// decision costs at most one API timeout before the rerun on upstream.
	/// </summary>
	/// <param name="code">The code of the first failure.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(ParkingApiFailures.StaleCode)]
	[InlineData(ParkingApiFailures.UnavailableCode)]
	public async Task GetZonesAsync_OnTheApiPathAfterAFailure_ShouldNotCallTheApiAgain(string code)
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);
		rig.ApiFails(code);
		using var attempt = rig.Choice.Begin(DataSourcePath.Api);
		await rig.ZonesAsync();

		var second = await rig.ZonesAsync();

		second.IsFailure.Should().BeTrue();
		second.Error.Code.Should().Be(code);
		attempt.Failures.Should().Equal(code);
		await rig.Api.ReceivedWithAnyArgs(1).GetZonesAsync(default!, default);
		await rig.Upstream.DidNotReceiveWithAnyArgs().GetZonesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that a failure that is neither stale nor unavailable is returned but does not make the decision fall back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_OnTheApiPathWithAnotherFailure_ShouldNotRecordIt()
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);
		rig.ApiFails(OtherCode);
		using var attempt = rig.Choice.Begin(DataSourcePath.Api);

		var result = await rig.ZonesAsync();

		result.Error.Code.Should().Be(OtherCode);
		attempt.HasFailed.Should().BeFalse();
	}
	#endregion

	#region Outside A Decision Tests
	/// <summary>
	/// Verifies that outside a decision the mode Upstream reads upstream only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_OutsideADecisionInUpstreamMode_ShouldReadUpstreamOnly()
	{
		var rig = new Rig(DataSourceMode.Upstream);

		var result = await rig.ZonesAsync();

		result.Value.Should().ContainSingle().Which.Should().Be(UpstreamZone);
		await rig.Api.DidNotReceiveWithAnyArgs().GetZonesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that outside a decision the mode Api returns the failure of the API and never asks upstream.
	/// </summary>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(ParkingApiFailures.StaleCode)]
	[InlineData(ParkingApiFailures.UnavailableCode)]
	public async Task GetZonesAsync_OutsideADecisionInApiMode_ShouldReturnTheFailureWithoutFallback(string code)
	{
		var rig = new Rig(DataSourceMode.Api);
		rig.ApiFails(code);

		var result = await rig.ZonesAsync();

		result.Error.Code.Should().Be(code);
		await rig.Upstream.DidNotReceiveWithAnyArgs().GetZonesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that outside a decision the fallback mode reads the API when it answers.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_OutsideADecisionInFallbackModeWhenTheApiAnswers_ShouldReadTheApiOnly()
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);

		var result = await rig.ZonesAsync();

		result.Value.Should().ContainSingle().Which.Should().Be(ApiZone);
		await rig.Upstream.DidNotReceiveWithAnyArgs().GetZonesAsync(default!, default);
		rig.Log.Entries.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that outside a decision the fallback mode makes the one call again on upstream after a stale or unavailable answer, and logs it.
	/// </summary>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(ParkingApiFailures.StaleCode)]
	[InlineData(ParkingApiFailures.UnavailableCode)]
	public async Task GetZonesAsync_OutsideADecisionInFallbackModeWhenTheApiFails_ShouldFallBackToUpstream(string code)
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);
		rig.ApiFails(code);

		var result = await rig.ZonesAsync();

		result.Value.Should().ContainSingle().Which.Should().Be(UpstreamZone);
		rig.Log.Entries.Should().Equal($"fallback {code}");
	}

	/// <summary>
	/// Verifies that outside a decision the fallback mode does not fall back for another failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_OutsideADecisionInFallbackModeWithAnotherFailure_ShouldNotFallBack()
	{
		var rig = new Rig(DataSourceMode.ApiWithUpstreamFallback);
		rig.ApiFails(OtherCode);

		var result = await rig.ZonesAsync();

		result.Error.Code.Should().Be(OtherCode);
		await rig.Upstream.DidNotReceiveWithAnyArgs().GetZonesAsync(default!, default);
	}
	#endregion

	#region Port Tests
	/// <summary>
	/// Verifies that the maille options always come from upstream, on every path and in every mode, because the port does not carry the municipality.
	/// </summary>
	/// <param name="mode">The mode.</param>
	/// <param name="useApiPath">Whether the decision reads from the API.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(DataSourceMode.Api, true)]
	[InlineData(DataSourceMode.ApiWithUpstreamFallback, true)]
	[InlineData(DataSourceMode.Api, false)]
	public async Task GetMailleOptionsAsync_InAnyMode_ShouldAlwaysComeFromUpstream(DataSourceMode mode, bool useApiPath)
	{
		var rig = new Rig(mode);
		var options = Result.Success<IReadOnlyList<MailleOption>>([]);
		rig.Upstream.GetMailleOptionsAsync(Arg.Any<CancellationToken>()).Returns(options);
		using var attempt = useApiPath ? rig.Choice.Begin(DataSourcePath.Api) : null;

		var result = await rig.Client.GetMailleOptionsAsync(CancellationToken.None);

		result.Should().Be(options);
		await rig.Api.DidNotReceiveWithAnyArgs().GetMailleOptionsAsync(default);
	}

	/// <summary>
	/// Verifies that the address points go to the client of the path that applies.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddressPoints_ShouldGoToTheClientOfThePathThatApplies()
	{
		var (upstream, api, choice, router) = Ports<IAddressPointsClient>();
		var client = new ModeSwitchingAddressPointsClient(upstream, api, router);
		upstream.GetAddressPointsAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<AddressPoint>>([]));
		api.GetAddressPointsAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<AddressPoint>>([]));

		using (choice.Begin(DataSourcePath.Api))
		{
			_ = await client.GetAddressPointsAsync(Box, CancellationToken.None);
		}

		using (choice.Begin(DataSourcePath.Upstream))
		{
			_ = await client.GetAddressPointsAsync(Box, CancellationToken.None);
		}

		await api.Received(1).GetAddressPointsAsync(Box, Arg.Any<CancellationToken>());
		await upstream.Received(1).GetAddressPointsAsync(Box, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the parking rules go to the client of the path that applies.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Rules_ShouldGoToTheClientOfThePathThatApplies()
	{
		var (upstream, api, choice, router) = Ports<IParkingRulesClient>();
		var client = new ModeSwitchingParkingRulesClient(upstream, api, router);
		var rules = Result.Success<IReadOnlyDictionary<string, ParkingRule>>(new Dictionary<string, ParkingRule>(StringComparer.Ordinal));
		upstream.GetRulesAsync(Arg.Any<string?>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(rules);
		api.GetRulesAsync(Arg.Any<string?>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(rules);

		using (choice.Begin(DataSourcePath.Api))
		{
			_ = await client.GetRulesAsync("code", DateTimeOffset.UnixEpoch, CancellationToken.None);
		}

		using (choice.Begin(DataSourcePath.Upstream))
		{
			_ = await client.GetRulesAsync("code", DateTimeOffset.UnixEpoch, CancellationToken.None);
		}

		await api.Received(1).GetRulesAsync("code", DateTimeOffset.UnixEpoch, Arg.Any<CancellationToken>());
		await upstream.Received(1).GetRulesAsync("code", DateTimeOffset.UnixEpoch, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the roadworks, car parks and chargers go to the client of the path that applies.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task MobilityLayers_ShouldGoToTheClientOfThePathThatApplies()
	{
		var (upstream, api, choice, router) = Ports<IMobilityLayersClient>();
		var client = new ModeSwitchingMobilityLayersClient(upstream, api, router);
		foreach (var port in new[] { upstream, api })
		{
			port.GetWorksAsync(Arg.Any<GeoBox>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<WorkItem>>([]));
			port.GetCarParksAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<CarPark>>([]));
			port.GetChargersAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<ChargingPoint>>([]));
		}

		using (choice.Begin(DataSourcePath.Api))
		{
			_ = await client.GetWorksAsync(Box, DateTimeOffset.UnixEpoch, CancellationToken.None);
			_ = await client.GetCarParksAsync(Box, CancellationToken.None);
			_ = await client.GetChargersAsync(Box, CancellationToken.None);
		}

		await api.Received(1).GetWorksAsync(Box, DateTimeOffset.UnixEpoch, Arg.Any<CancellationToken>());
		await api.Received(1).GetCarParksAsync(Box, Arg.Any<CancellationToken>());
		await api.Received(1).GetChargersAsync(Box, Arg.Any<CancellationToken>());
		await upstream.DidNotReceiveWithAnyArgs().GetWorksAsync(default!, default, default);
		await upstream.DidNotReceiveWithAnyArgs().GetCarParksAsync(default!, default);
		await upstream.DidNotReceiveWithAnyArgs().GetChargersAsync(default!, default);
	}

	/// <summary>
	/// Verifies that the City documents (headers and download) go to the client of the path that applies.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CityDocuments_ShouldGoToTheClientOfThePathThatApplies()
	{
		var (upstream, api, choice, router) = Ports<ICityDocumentsClient>();
		var client = new ModeSwitchingCityDocumentsClient(upstream, api, router);
		foreach (var port in new[] { upstream, api })
		{
			port.GetHeadersAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new DocumentHeaders(200, null, null)));
			port.DownloadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new DownloadedDocument(true, "sha")));
		}

		using (choice.Begin(DataSourcePath.Upstream))
		{
			_ = await client.GetHeadersAsync("url", CancellationToken.None);
			_ = await client.DownloadAsync("url", CancellationToken.None);
		}

		await upstream.Received(1).GetHeadersAsync("url", Arg.Any<CancellationToken>());
		await upstream.Received(1).DownloadAsync("url", Arg.Any<CancellationToken>());
		await api.DidNotReceiveWithAnyArgs().GetHeadersAsync(default!, default);
		await api.DidNotReceiveWithAnyArgs().DownloadAsync(default!, default);
	}

	/// <summary>
	/// Verifies that the guards of the constructors reject missing arguments.
	/// </summary>
	[Fact]
	public void Constructors_WithAMissingArgument_ShouldThrow()
	{
		var rig = new Rig(DataSourceMode.Upstream);
		var router = new DataSourceRouter(rig.Config, rig.Choice, rig.Log, NullLogger<DataSourceRouter>.Instance);

		var noUpstream = () => new ModeSwitchingParkingBrusselsClient(null!, rig.Api, router); // null on purpose: proves the guard clause rejects it
		var noApi = () => new ModeSwitchingParkingBrusselsClient(rig.Upstream, null!, router); // null on purpose: proves the guard clause rejects it
		var noRouter = () => new ModeSwitchingParkingBrusselsClient(rig.Upstream, rig.Api, null!); // null on purpose: proves the guard clause rejects it
		var noConfig = () => new DataSourceRouter(null!, rig.Choice, rig.Log, NullLogger<DataSourceRouter>.Instance); // null on purpose: proves the guard clause rejects it
		var noChoice = () => new DataSourceRouter(rig.Config, null!, rig.Log, NullLogger<DataSourceRouter>.Instance); // null on purpose: proves the guard clause rejects it
		var noLog = () => new DataSourceRouter(rig.Config, rig.Choice, null!, NullLogger<DataSourceRouter>.Instance); // null on purpose: proves the guard clause rejects it
		var noLogger = () => new DataSourceRouter(rig.Config, rig.Choice, rig.Log, null!); // null on purpose: proves the guard clause rejects it

		noUpstream.Should().Throw<ArgumentNullException>();
		noApi.Should().Throw<ArgumentNullException>();
		noRouter.Should().Throw<ArgumentNullException>();
		noConfig.Should().Throw<ArgumentNullException>();
		noChoice.Should().Throw<ArgumentNullException>();
		noLog.Should().Throw<ArgumentNullException>();
		noLogger.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
