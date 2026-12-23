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
	/// A good answer (the removed mode field is still sent for old apps): minimum 1.1.0 and a shorter age for the zones.
	/// </summary>
	private const string GoodAnswer = """{"dataSourceMode":"ApiWithUpstreamFallback","minimumAppVersion":"1.1.0","maximumAges":{"Zones":1800}}""";
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Everything a test needs: the provider and the stub of the server.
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
			Provider = new ClientConfigProvider(clients, new FixedAppVersion(), NullLogger<ClientConfigProvider>.Instance);
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the stub of the server.
		/// </summary>
		public StubHttpMessageHandler Handler { get; }

		/// <summary>
		/// Gets the provider under test.
		/// </summary>
		public ClientConfigProvider Provider { get; }
		#endregion
	}
	#endregion

	#region Default Tests
	/// <summary>
	/// Verifies that before anything is loaded the configuration is the built-in default: no minimum, the ages of the policy.
	/// </summary>
	[Fact]
	public void Current_BeforeAnythingIsLoaded_ShouldBeTheBuiltInDefault()
	{
		var rig = new Rig();

		rig.Provider.Current.Should().Be(ClientConfigSnapshot.Default);
		rig.Provider.Current.MinimumAppVersion.Should().Be(new Version(0, 0, 0));
		rig.Provider.Current.MaximumAges["Works"].Should().Be(TimeSpan.FromHours(3));
		rig.Provider.IsUpdateRequired.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that nothing is kept on the phone: initializing asks the server for nothing and leaves the default, so that a phone that starts
	/// offline uses the default until the next good answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task InitializeAsync_NothingKept_ShouldKeepTheDefaultAndAskNothing()
	{
		var rig = new Rig(_ => throw new HttpRequestException("down"));

		await rig.Provider.InitializeAsync();
		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Should().Be(ClientConfigSnapshot.Default);
	}
	#endregion

	#region Refresh Tests
	/// <summary>
	/// Verifies that the City documents the server asks for reach the snapshot, and that an answer without them gives none.
	/// </summary>
	/// <param name="answer">The answer of the server.</param>
	/// <param name="expected">The number of documents asked for, or -1 for none.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{},"cityDocumentsWanted":["https://www.bruxelles.be/a.pdf"]}""", 1)]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{}}""", -1)]
	public async Task RefreshAsync_ShouldCopyTheWantedCityDocuments(string answer, int expected)
	{
		var rig = new Rig(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, answer));

		await rig.Provider.RefreshAsync();

		(rig.Provider.Current.CityDocumentsWanted?.Count ?? -1).Should().Be(expected);
	}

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

		rig.Provider.Current.MinimumAppVersion.Should().Be(new Version(1, 1, 0));
		rig.Provider.Current.MaximumAges["Zones"].Should().Be(TimeSpan.FromMinutes(30));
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
		var rig = new Rig(_ => status == 0 ? throw new HttpRequestException("down") : StubHttpMessageHandler.Text((HttpStatusCode)status, body));
		await rig.Provider.InitializeAsync();
		var before = rig.Provider.Current;

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Should().BeSameAs(before);
	}

	/// <summary>
	/// Verifies that an answer that fails a check is neither used nor kept, and that the earlier configuration stays.
	/// </summary>
	/// <param name="answer">The answer.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"banana","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"9.0.0","maximumAges":{}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{"Zones":-5}}""")]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"","maximumAges":{}}""")]
	public async Task RefreshAsync_WithAnAnswerThatFailsACheck_ShouldNeitherUseNorKeepIt(string answer)
	{
		var rig = new Rig(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, answer));

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Should().Be(ClientConfigSnapshot.Default);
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

		rig.Provider.Current.MaximumAges.Should().BeEquivalentTo(ClientConfigSnapshot.Default.MaximumAges);
	}

	/// <summary>
	/// Verifies that the availability switch of the server is taken over, and that an answer from a server that does not send it (an
	/// older server) is read as off.
	/// </summary>
	/// <param name="answer">The body of the answer.</param>
	/// <param name="expected">Whether the feature is expected on.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{},"availability":true}""", true)]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{},"availability":false}""", false)]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{}}""", false)]
	public async Task RefreshAsync_ShouldReadTheAvailabilitySwitchAndTreatAMissingOneAsOff(string answer, bool expected)
	{
		var rig = new Rig(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, answer));

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.Availability.Should().Be(expected);
		ClientConfigSnapshot.Default.Availability.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the switch of the occupied parking spaces is taken over, and that a missing one is off.
	/// </summary>
	/// <param name="answer">The body of the answer.</param>
	/// <param name="expected">Whether the feature is expected on.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{},"occupiedSpaces":true}""", true)]
	[InlineData("""{"dataSourceMode":"Api","minimumAppVersion":"1.0.0","maximumAges":{}}""", false)]
	public async Task RefreshAsync_ShouldReadTheOccupiedSpacesSwitchAndTreatAMissingOneAsOff(string answer, bool expected)
	{
		var rig = new Rig(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, answer));

		await rig.Provider.RefreshAsync();

		rig.Provider.Current.OccupiedSpaces.Should().Be(expected);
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
		var rig = new Rig();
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
	}

	/// <summary>
	/// Verifies that the guards of the constructor and of <c>Pin</c> reject missing arguments.
	/// </summary>
	[Fact]
	public void Constructor_WithAMissingArgument_ShouldThrow()
	{
		var clients = Substitute.For<IHttpClientFactory>();
		var version = new FixedAppVersion();
		var logger = NullLogger<ClientConfigProvider>.Instance;

		var noClients = () => new ClientConfigProvider(null!, version, logger); // null on purpose: proves the guard clause rejects it
		var noVersion = () => new ClientConfigProvider(clients, null!, logger); // null on purpose: proves the guard clause rejects it
		var noLogger = () => new ClientConfigProvider(clients, version, null!); // null on purpose: proves the guard clause rejects it
		var noPin = () => new Rig().Provider.Pin(null!); // null on purpose: proves the guard clause rejects it

		noClients.Should().Throw<ArgumentNullException>();
		noVersion.Should().Throw<ArgumentNullException>();
		noLogger.Should().Throw<ArgumentNullException>();
		noPin.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
