using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.AddressSearch.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Infrastructure.Features.AccountResources;
using ParkingTracker.Infrastructure.Features.Accounts;
using ParkingTracker.Infrastructure.Features.AddressSearch;
using ParkingTracker.Infrastructure.Features.Availability;
using ParkingTracker.Infrastructure.Features.CarSharing;
using ParkingTracker.Infrastructure.Features.OccupiedSpaces;
using ParkingTracker.Infrastructure.Features.PaidHours;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using ParkingTracker.Infrastructure.Features.Sectors;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Features.VehicleCatalogue;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using Pivot.Framework.Tools.DependencyInjection;
using Pivot.Framework.Tools.DependencyInjection.Abstractions;

namespace ParkingTracker.Infrastructure;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Registers the Infrastructure layer, the implementations of the Application ports, by convention
///              (each concrete class against its matching interface), called from the composition root. The five source ports of the
///              decision engine come from the parking data API (<see cref="ParkingDataApiExtensions"/>).
/// </summary>
public sealed class InfrastructureServiceInstaller : BaseServiceInstaller, IServiceInstaller
{
	#region IServiceInstaller Implementation
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public void Install(IServiceCollection services, IConfiguration configuration, bool includeConventionBasedRegistration = true)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		if (includeConventionBasedRegistration)
		{
			IncludeConventionBasedRegistrations(services, configuration, [AssemblyReference.Assembly]);
		}

		// After the convention-based registration, so that the typed clients below are the ones that resolve. The five source ports
		// resolve to the API client; only the maille options of the parking client still go to the upstream service.
		AddAccountClients(services);
		AddCityDocumentsCourier(services);
		services.AddParkingDataApiClients();

		// One gate for every search: the usage policy of Nominatim is per application, not per client instance.
		services.AddSingleton(_ => new AddressSearchGate(TimeProvider.System));

		// Nominatim answers in the language of the request: French, as the first version of the app asked.
		AddSourceClient<IAddressSearch, NominatimClient>(services, client => client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr"));

		// Photon takes the language in the request address, and has no gate: the view model debounces what it sends (ADR-0041).
		AddSourceClient<IAddressSuggestions, PhotonClient>(services);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers the client of the account API: one HTTP client without a bearer (challenge, exchange and refresh) and the session client
	/// whose HTTP client adds the bearer and refreshes it. The refresher is one instance, so that concurrent callers share a refresh.
	/// </summary>
	/// <param name="services">The service collection.</param>
	private static void AddAccountClients(IServiceCollection services)
	{
		// The host replaces the address for its build; the clock and the token store come from the host as well.
		services.TryAddSingleton(SessionApiSettings.Default);
		services.TryAddSingleton(TimeProvider.System);
		services.AddSingleton(provider => new AccessTokenRefresher(
			provider.GetRequiredService<IHttpClientFactory>(),
			provider.GetRequiredService<ISessionTokenStore>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<ILogger<AccessTokenRefresher>>()));
		services.AddTransient<AuthenticatedHandler>();

		// Every client of our own API says which language the app shows, so that the error texts come in it (ADR-0044). The upstream
		// services (Nominatim, Photon, the official sources) do not get the header from here.
		services.AddTransient<LanguageHeaderHandler>();
		services.AddHttpClient(SessionApiClient.ClientName, ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>();
		services.AddHttpClient<ISessionClient, SessionClient>(ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
		services.AddHttpClient<IPreferencesClient, PreferencesClient>(ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();

		// The account resources (ADR-0043): one typed client per resource, each with the sign-in and the language of the app.
		services.AddHttpClient<ICardClient, CardClient>(ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
		services.AddHttpClient<IVehicleClient, VehicleClient>(ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
		services.AddHttpClient<IParkingSessionClient, ParkingSessionClient>(ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
		services.AddHttpClient<IPlacesClient, PlacesClient>(ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
		services.AddHttpClient<ICarShareClient, CarShareClient>(ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();

		// Spot availability (ADR-0045): the HTTP client adds the sign-in and the language. The sender and the reader are one instance each:
		// the reader keeps the last answer of a few boxes in memory for the 60 seconds the server allows.
		services.AddHttpClient(AvailabilityEventClient.ClientName, ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
		services.AddSingleton<IAvailabilityEventClient, AvailabilityEventClient>();
		services.AddSingleton<IAvailabilityReadClient, AvailabilityReadClient>();

		// Occupied parking spaces (ADR-0054): only signed-in users may read them.
		services.AddHttpClient<IOccupiedSpaceClient, OccupiedSpaceClient>(ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();

		// One instance: the reference data comes from the API once, is held in memory and is revalidated with its entity tag (ADR-0043).
		services.AddSingleton<IReferenceData, ApiReferenceData>();
		services.AddSingleton<IReferenceDataPrimer>(provider => (ApiReferenceData)provider.GetRequiredService<IReferenceData>());
		services.AddHttpClient(ApiReferenceData.ClientName, ConfigureParkingApiClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();

		// One instance: the car models of a make come from the API (ADR-0048), are held in memory for an hour, and an unreachable API only leaves the list empty.
		services.AddSingleton<IVehicleModels, ApiVehicleModels>();
		services.AddHttpClient(ApiVehicleModels.ClientName, ConfigureParkingApiClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
	}

	/// <summary>
	/// Registers the courier of the City documents (ADR-0053) with its two HTTP clients: the one that reads the City's website carries no
	/// sign-in and follows no redirect, the one that sends to our server carries the sign-in. The courier is one instance, because it
	/// keeps in memory that a delivery runs or failed.
	/// </summary>
	/// <param name="services">The service collection.</param>
	private static void AddCityDocumentsCourier(IServiceCollection services)
	{
		services.AddHttpClient(CityDocumentsCourier.CityClientName, ConfigureSourceClient)
			.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
		services.AddHttpClient(CityDocumentsCourier.ServerClientName, ConfigureCityDocumentsUploadClient)
			.AddHttpMessageHandler<LanguageHeaderHandler>()
			.AddHttpMessageHandler<AuthenticatedHandler>();
		services.AddSingleton<ICityDocumentsCourier, CityDocumentsCourier>();
	}

	/// <summary>
	/// Sets up the client that uploads a City document: the account API client with the longer limit of time of a download, because it
	/// sends a file over the mobile network.
	/// </summary>
	/// <param name="provider">The service provider, which holds the address.</param>
	/// <param name="client">The HTTP client to set up.</param>
	private static void ConfigureCityDocumentsUploadClient(IServiceProvider provider, HttpClient client)
	{
		ConfigureAccountClient(provider, client);
		client.Timeout = SourceTimeouts.Default.Download;
	}

	/// <summary>
	/// Sets the address, the limit of time and the user agent of an account API client.
	/// </summary>
	/// <param name="provider">The service provider, which holds the address.</param>
	/// <param name="client">The HTTP client to set up.</param>
	internal static void ConfigureAccountClient(IServiceProvider provider, HttpClient client)
	{
		client.BaseAddress = provider.GetRequiredService<SessionApiSettings>().BaseAddress;
		client.Timeout = TimeSpan.FromSeconds(20);
		client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ParkingTracker", "1.0"));
	}

	/// <summary>
	/// Sets the address and the user agent of the parking data API client, with the limit of time of ADR-0043 section 3.
	/// </summary>
	/// <param name="provider">The service provider, which holds the address.</param>
	/// <param name="client">The HTTP client to set up.</param>
	internal static void ConfigureParkingApiClient(IServiceProvider provider, HttpClient client)
	{
		ConfigureAccountClient(provider, client);
		client.Timeout = TimeSpan.FromSeconds(ParkingDataApiExtensions.ParkingApiTimeoutSeconds);
	}

	/// <summary>
	/// Registers a source client as a typed HTTP client under its own type, for the client that reads the maille options of the upstream service.
	/// </summary>
	/// <typeparam name="TClient">The HTTP client that implements a port.</typeparam>
	/// <param name="services">The service collection.</param>
	internal static void AddSourceClient<TClient>(IServiceCollection services)
		where TClient : class
	{
		services.AddHttpClient<TClient>(ConfigureSourceClient);
	}

	/// <summary>
	/// Registers a source client as a typed HTTP client behind its port.
	/// </summary>
	/// <typeparam name="TPort">The port the screens and handlers depend on.</typeparam>
	/// <typeparam name="TClient">The HTTP client that implements the port.</typeparam>
	/// <param name="services">The service collection.</param>
	/// <param name="configure">Extra settings of the HTTP client of this source, or <see langword="null"/> for none.</param>
	internal static void AddSourceClient<TPort, TClient>(IServiceCollection services, Action<HttpClient>? configure = null)
		where TPort : class
		where TClient : class, TPort
	{
		services.AddHttpClient<TPort, TClient>(client =>
		{
			ConfigureSourceClient(client);
			configure?.Invoke(client);
		});
	}

	/// <summary>
	/// Sets the limit of time, the user agent and the cache headers of an upstream source client.
	/// </summary>
	/// <param name="client">The HTTP client to set up.</param>
	private static void ConfigureSourceClient(HttpClient client)
	{
		// The limit of time is applied per call by the client, so that it can tell a timeout from a cancellation.
		client.Timeout = Timeout.InfiniteTimeSpan;
		client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ParkingTracker", "1.0"));
		client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
	}
	#endregion
}
