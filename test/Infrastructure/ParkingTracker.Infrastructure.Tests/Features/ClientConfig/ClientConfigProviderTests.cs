using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Infrastructure.Features.ClientConfig;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="ClientConfigProvider"/> (architecture 5.9): the built-in default, the kept copy loaded once, a good answer
///              replacing and being kept, and every failed refresh keeping what the phone has. The guards on the minimum version (not a
///              version, a major version more than one above the app's) and on the other values apply to the answer and to the kept copy
///              alike, and a value that fails them is neither used nor kept. The app is version 1.2.0 in these tests.
/// </summary>
public sealed class ClientConfigProviderTests
{
	#region Constants
	/// <summary>
	/// A good answer: the fallback mode, minimum 1.1.0 and a shorter age for the zones.
	/// </summary>
	private const string GoodAnswer = """{"dataSourceMode":"ApiWithUpstreamFallback","minimumAppVersion":"1.1.0","maximumAges":{"Zones":1800}}""";
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Everything a test needs: the provider, its kept copy and the stub of the server.
	/// </summary>
	private sealed class Rig
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Rig"/> class.
		/// </summary>
		/// <param name="respond">Answers the request for the configuration.</param>
		public Rig(Func<HttpRequestMessage, HttpResponseMessage>? respond = null)
		{
			var handler = new StubHttpMessageHandler((request, _) => Task.FromResult((respond ?? (_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, GoodAnswer)))(request)));
			Handler = handler;
			var clients = Substitute.For<IHttpClientFactory>();
			clients.CreateClient(ClientConfigProvider.ClientName).Returns(_ => new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test/") });
			Provider = new ClientConfigProvider(clients, Cache, new FixedAppVersion(), NullLogger<ClientConfigProvider>.Instance);
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the stub of the server.
		/// </summary>
		public StubHttpMessageHandler Handler { get; }

		/// <summary>
		/// Gets the kept copy.
		/// </summary>
		public InMemoryClientConfigCache Cache { get; } = new();

		/// <summary>
		/// Gets the provider under test.
		/// </summary>
		public ClientConfigProvider Provider { get; }
		#endregion
	}
	#endregion

	#region Default And Kept Copy Tests
	/// <summary>
	/// Verifies that before anything is loaded the configuration is the built-in default: Upstream, no minimum, the ages of the policy.
	/// </summary>
	[Fact]
	public void Current_BeforeAnythingIsLoaded_ShouldBeTheBuiltInDefault()
	{
		var rig = new Rig();

		rig.Provider.Current.Should().Be(ClientConfigSnapshot.Default);
		rig.Provider.Current.Mode.Should().Be(DataSourceMode.Upstream);
		rig.Provider.Current.MinimumAppVersion.Should().Be(new Version(0, 0, 0));
		rig.Provider.Current.MaximumAges["Works"].Should().Be(TimeSpan.FromHours(3));
		rig.Provider.IsUpdateRequired.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the kept copy is loaded at start-up, with no network, and applies at once, and that it is loaded once only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task InitializeAsync_WithAKeptCopy_ShouldUseItWithoutAskingTheServerAndOnlyOnce()
	{
		var rig = new Rig { Cache = { Kept = GoodAnswer } };
		var changes = 0;
		rig.Provider.Changed += (_, _) => changes++;

		await rig.Provider.InitializeAsync();
		rig.Cache.Kept = """{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{}}""";
		await rig.Provider.InitializeAsync();

		rig.Provider.Current.Mode.Should().Be(DataSourceMode.ApiWithUpstreamFallback);
		rig.Provider.Current.MaximumAges["Zones"].Should().Be(TimeSpan.FromMinutes(30));
		rig.Provider.Current.MaximumAges["Works"].Should().Be(TimeSpan.FromHours(3));
		changes.Should().Be(1);
		rig.Handler.Requests.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an app older than the kept minimum is blocked on an offline start.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsUpdateRequired_WithAKeptMinimumAboveTheApp_ShouldBeTrueOffline()
	{
		var rig = new Rig { Cache = { Kept = """{"dataSourceMode":"Upstream","minimumAppVersion":"1.3.0","maximumAges":{}}""" } };

		await rig.Provider.InitializeAsync();

		rig.Provider.IsUpdateRequired.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a minimum equal to the version of the app, or below it, does not block it.
	/// </summary>
	/// <param name="minimum">The kept minimum.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("1.2.0")]
	[InlineData("1.2")]
	[InlineData("1.1.9")]
	[InlineData("0.0.0")]
	public async Task IsUpdateRequired_WithAKeptMinimumUpToTheApp_ShouldBeFalse(string minimum)
	{
		var rig = new Rig { Cache = { Kept = $$$"""{"dataSourceMode":"Upstream","minimumAppVersion":"{{{minimum}}}","maximumAges":{}}""" } };

		await rig.Provider.InitializeAsync();

		rig.Provider.IsUpdateRequired.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a kept copy that is corrupt, unreadable or fails a check leaves the default (minimum 0.0.0), without an exception.
	/// </summary>
	/// <param name="kept">The kept text.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("not json")]
	[InlineData("{")]
	[InlineData("[]")]
	[InlineData("""{"dataSourceMode":"Sideways","minimumAppVersion":"1.0.0","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"1","minimumAppVersion":"1.0.0","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"banana","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"3.0.0","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{"Zones":0}}""")]
	[InlineData("")]
	public async Task InitializeAsync_WithAnUnusableKeptCopy_ShouldKeepTheDefault(string kept)
	{
		var rig = new Rig { Cache = { Kept = kept } };

		await rig.Provider.InitializeAsync();

		rig.Provider.Current.Should().Be(ClientConfigSnapshot.Default);
		rig.Provider.IsUpdateRequired.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a kept copy that cannot be read from the storage leaves the default.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task InitializeAsync_WhenTheStorageFails_ShouldKeepTheDefault()
	{
		var rig = new Rig { Cache = { FailReads = true } };

		await rig.Provider.InitializeAsync();

		rig.Provider.Current.Should().Be(ClientConfigSnapshot.Default);
	}

	/// <summary>
	/// Verifies that a minimum whose major version is one above the app's is believed, and two above is ignored.
	/// </summary>
	/// <param name="minimum">The minimum.</param>
	/// <param name="isBlocked">Whether the app must be updated.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("2.0.0", true)]
	[InlineData("2.9.9", true)]
	[InlineData("3.0.0", false)]
	public async Task InitializeAsync_WithAMinimumAboveTheMajorVersion_ShouldApplyTheGuard(string minimum, bool isBlocked)
	{
		var rig = new Rig { Cache = { Kept = $$$"""{"dataSourceMode":"Upstream","minimumAppVersion":"{{{minimum}}}","maximumAges":{}}""" } };

		await rig.Provider.InitializeAsync();

		rig.Provider.IsUpdateRequired.Should().Be(isBlocked);
	}
	#endregion

	#region Refresh Tests
	/// <summary>
	/// Verifies that a good answer is used, kept and announced, from the route of the contract.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_WithAGoodAnswer_ShouldUseKeepAndAnnounceIt()
	{
		var rig = new Rig();
		var changes = 0;
		rig.Provider.Changed += (_, _) => changes++;

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Mode.Should().Be(DataSourceMode.ApiWithUpstreamFallback);
		rig.Provider.Current.MinimumAppVersion.Should().Be(new Version(1, 1, 0));
		rig.Provider.Current.MaximumAges["Zones"].Should().Be(TimeSpan.FromMinutes(30));
		rig.Cache.Writes.Should().Be(1);
		rig.Cache.Kept.Should().Contain("ApiWithUpstreamFallback");
		changes.Should().Be(1);
		rig.Handler.Requests.Should().Equal("GET https://api.example.test/api/v1/client-config");
	}

	/// <summary>
	/// Verifies that a refresh that fails, in any way, keeps the configuration in force and the kept copy.
	/// </summary>
	/// <param name="status">The status of the answer, or 0 for a network failure.</param>
	/// <param name="body">The body of the answer.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(401, "")]
	[InlineData(429, "")]
	[InlineData(500, "oops")]
	[InlineData(200, "not json")]
	[InlineData(200, "null")]
	[InlineData(0, "")]
	public async Task RefreshAsync_WhenItFails_ShouldKeepTheConfigurationInForce(int status, string body)
	{
		var rig = new Rig(_ => status == 0 ? throw new HttpRequestException("down") : StubHttpMessageHandler.Text((HttpStatusCode)status, body))
		{
			Cache = { Kept = GoodAnswer },
		};
		await rig.Provider.InitializeAsync();
		var before = rig.Provider.Current;

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Should().BeSameAs(before);
		rig.Cache.Kept.Should().Be(GoodAnswer);
		rig.Cache.Writes.Should().Be(0);
	}

	/// <summary>
	/// Verifies that an answer that fails a check is neither used nor kept, and that the earlier configuration stays.
	/// </summary>
	/// <param name="answer">The answer.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"banana","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"9.0.0","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"Sideways","minimumAppVersion":"1.0.0","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{"Zones":-5}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"","maximumAges":{}}""")]
	public async Task RefreshAsync_WithAnAnswerThatFailsACheck_ShouldNeitherUseNorKeepIt(string answer)
	{
		var rig = new Rig(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, answer));

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Should().Be(ClientConfigSnapshot.Default);
		rig.Cache.Writes.Should().Be(0);
	}

	/// <summary>
	/// Verifies that an answer without ages keeps the ages of the policy, and that unknown sources are left out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_WithoutAgesOrWithUnknownSources_ShouldKeepThePolicyAges()
	{
		var rig = new Rig(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, """{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{"Future":5}}"""));

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Mode.Should().Be(DataSourceMode.Api);
		rig.Provider.Current.MaximumAges.Should().BeEquivalentTo(ClientConfigSnapshot.Default.MaximumAges);
	}

	/// <summary>
	/// Verifies that a kept copy that cannot be written does not undo the answer in force.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_WhenTheCopyCannotBeKept_ShouldStillUseTheAnswer()
	{
		var rig = new Rig { Cache = { FailWrites = true } };

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Mode.Should().Be(DataSourceMode.ApiWithUpstreamFallback);
	}

	/// <summary>
	/// Verifies that a cancel by the caller is not swallowed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_WhenTheCallerCancels_ShouldThrow()
	{
		var rig = new Rig();
		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		var act = () => rig.Provider.RefreshAsync(source.Token);

		await act.Should().ThrowAsync<OperationCanceledException>();
	}
	#endregion

	#region Pin Tests
	/// <summary>
	/// Verifies that a pinned configuration replaces the one in force, is announced and is not replaced by a refresh or a kept copy.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Pin_ShouldReplaceTheConfigurationForTheRestOfTheRun()
	{
		var rig = new Rig { Cache = { Kept = """{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{}}""" } };
		var changes = 0;
		rig.Provider.Changed += (_, _) => changes++;
		var pinned = ClientConfigSnapshot.Default with { MinimumAppVersion = new Version(99, 0, 0) };

		rig.Provider.Pin(pinned);
		await rig.Provider.InitializeAsync();
		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Should().BeSameAs(pinned);
		rig.Provider.IsUpdateRequired.Should().BeTrue();
		changes.Should().Be(1);
		rig.Handler.Requests.Should().BeEmpty();
		rig.Cache.Writes.Should().Be(0);
	}

	/// <summary>
	/// Verifies that the guards of the constructor and of <c>Pin</c> reject missing arguments.
	/// </summary>
	[Fact]
	public void Constructor_WithAMissingArgument_ShouldThrow()
	{
		var clients = Substitute.For<IHttpClientFactory>();
		var cache = new InMemoryClientConfigCache();
		var version = new FixedAppVersion();
		var logger = NullLogger<ClientConfigProvider>.Instance;

		var noClients = () => new ClientConfigProvider(null!, cache, version, logger); // null on purpose: proves the guard clause rejects it
		var noCache = () => new ClientConfigProvider(clients, null!, version, logger); // null on purpose: proves the guard clause rejects it
		var noVersion = () => new ClientConfigProvider(clients, cache, null!, logger); // null on purpose: proves the guard clause rejects it
		var noLogger = () => new ClientConfigProvider(clients, cache, version, null!); // null on purpose: proves the guard clause rejects it
		var noPin = () => new Rig().Provider.Pin(null!); // null on purpose: proves the guard clause rejects it

		noClients.Should().Throw<ArgumentNullException>();
		noCache.Should().Throw<ArgumentNullException>();
		noVersion.Should().Throw<ArgumentNullException>();
		noLogger.Should().Throw<ArgumentNullException>();
		noPin.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
