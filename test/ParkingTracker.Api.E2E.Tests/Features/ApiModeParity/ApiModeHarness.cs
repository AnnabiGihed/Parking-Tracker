using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Application.Features.Sectors.Services;
using ParkingTracker.Application.Features.SpotDecisions.Services;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.Parity;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.TestDoubles;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.ApiModeParity;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Wires the production decision code of one recorded scenario to the real API: a migrated PostGIS database of its own
///              holds the rows the scenario's recorded answers give (published like a job does), the API runs on its real
///              composition with its clock moved to the recorded moment so that the data is fresh, and the phone's adapter
///              <see cref="ParkingDataApiClient"/> over an HTTP client with a signed-in bearer token is every source of the engine.
/// </summary>
internal sealed class ApiModeHarness : IAsyncDisposable
{
	#region Constants
	/// <summary>
	/// The Google subject of the signed-in driver.
	/// </summary>
	private const string Subject = "google-subject-api-mode-parity";
	#endregion

	#region Fields
	/// <summary>
	/// The API with its database and sign-in.
	/// </summary>
	private readonly SignInHarness api;

	/// <summary>
	/// The HTTP client of the adapter.
	/// </summary>
	private readonly HttpClient http;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiModeHarness"/> class.
	/// </summary>
	/// <param name="scenario">The recorded scenario.</param>
	/// <param name="data">The rows published for it.</param>
	/// <param name="api">The API with its database and sign-in.</param>
	/// <param name="http">The HTTP client of the adapter.</param>
	private ApiModeHarness(ParityScenario scenario, ParityFixtureData data, SignInHarness api, HttpClient http)
	{
		Scenario = scenario;
		Data = data;
		this.api = api;
		this.http = http;
		var zone = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Romance Standard Time" : "Europe/Brussels");
		Clock = new FixedTimeProvider(scenario.Clock, zone);

		// The phone checks the age of the data by its own clock (5.7), which here is the recorded moment the data was published at.
		Sources = new ParkingDataApiClient(http, new DefaultClientConfigProvider(), Clock);
		Checker = new OfficialListChecker(Sources);
		Contexts = new DecisionContextFactory(new StaticSettingsStore(scenario.Card), new SeedReferenceData(), Checker);
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the services of the API, whose clock stands at the recorded moment.
	/// </summary>
	public IServiceProvider Services => api.Factory.Services;

	/// <summary>
	/// Gets the connection of the database's owner, to publish more data.
	/// </summary>
	public string ConnectionString => api.Database.OwnerConnectionString;

	/// <summary>
	/// Gets the recorded scenario.
	/// </summary>
	public ParityScenario Scenario { get; }

	/// <summary>
	/// Gets the rows published for the scenario and the sources that are not.
	/// </summary>
	public ParityFixtureData Data { get; }

	/// <summary>
	/// Gets the adapter that serves every source port.
	/// </summary>
	public ParkingDataApiClient Sources { get; }

	/// <summary>
	/// Gets the recorded clock of the phone.
	/// </summary>
	public FixedTimeProvider Clock { get; }

	/// <summary>
	/// Gets the official-document checker.
	/// </summary>
	public OfficialListChecker Checker { get; }

	/// <summary>
	/// Gets the factory of the decision context.
	/// </summary>
	public DecisionContextFactory Contexts { get; }

	/// <summary>
	/// Gets a runner that answers the steps of a decision from the API.
	/// </summary>
	public DecisionStepRunner Runner => new(Sources, Sources, Sources, Sources);

	/// <summary>
	/// Gets a provider that evaluates an area from the API.
	/// </summary>
	public AreaStatusProvider Areas => new(Sources, Sources, Sources);
	#endregion

	#region Factory Methods
	/// <summary>
	/// Starts the API on a database of its own, publishes the rows of the scenario and signs a driver in.
	/// </summary>
	/// <param name="server">The shared PostGIS server.</param>
	/// <param name="scenario">The recorded scenario.</param>
	/// <returns>The harness; the caller disposes it.</returns>
	public static async Task<ApiModeHarness> StartAsync(PostgisServer server, ParityScenario scenario)
	{
		ArgumentNullException.ThrowIfNull(server);
		ArgumentNullException.ThrowIfNull(scenario);
		var clock = new AdjustableClock();
		var host = await SignInHarness.StartAsync(server, configureServices: UseClock(clock)).ConfigureAwait(false);

		// The token is issued and checked on the real clock; only then does the API's clock move to the recorded moment.
		var tokens = await host.SignInAsync(Subject).ConfigureAwait(false);
		clock.Advance(scenario.Clock - DateTimeOffset.UtcNow);
		var data = ParityFixtureLoader.Load(scenario);
		var seeder = new ParkingDataSeeder(host.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await ParityFixturePublisher.PublishAsync(seeder, data, scenario.Clock).ConfigureAwait(false);
		}

		var client = host.Factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
		return new ApiModeHarness(scenario, data, host, client);
	}
	#endregion

	#region IAsyncDisposable Implementation
	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		Checker.Dispose();
		http.Dispose();
		await api.DisposeAsync().ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the container change that replaces the system clock of the API.
	/// </summary>
	/// <param name="clock">The clock the API should use.</param>
	/// <returns>The change.</returns>
	private static Action<IServiceCollection> UseClock(AdjustableClock clock)
	{
		return services =>
		{
			services.RemoveAll<TimeProvider>();
			_ = services.AddSingleton<TimeProvider>(clock);
		};
	}
	#endregion
}
