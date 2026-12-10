using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Infrastructure.Features.Accounts;
using ParkingTracker.Infrastructure.Features.ClientConfig;
using ParkingTracker.Infrastructure.Features.PaidHours;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using ParkingTracker.Infrastructure.Features.Sectors;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Features.Zones;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

namespace ParkingTracker.Infrastructure.Features.DataSources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers what the phone needs to read its parking data in the mode the server picks (ADR-0016, architecture 5.9): the
///              five upstream clients and the parking data API client as concrete typed clients, the mode-switching clients as the five
///              source ports, and the configuration provider that holds the mode. The shadow comparison does not call this; it keeps the
///              ports on the upstream clients (<see cref="UpstreamSourceClientsExtensions.AddUpstreamSourceClients"/>). The host provides
///              <see cref="IClientConfigCache"/>, <see cref="IAppVersion"/> and the Application layer's choice and log.
/// </summary>
internal static class DataSourceModeExtensions
{
	#region Constants
	/// <summary>
	/// The limit of time of a call to the parking data API, in seconds (ADR-0024); the account clients keep 20.
	/// </summary>
	public const int ParkingApiTimeoutSeconds = 12;
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the clients, the mode-switching ports and the configuration provider.
	/// </summary>
	/// <param name="services">The service collection; the account clients must be registered as well.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddDataSourceModeClients(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddSingleton<IReferenceData, ReferenceDataProvider>();
		_ = services.AddSingleton(SourceTimeouts.Default);
		services.TryAddTransient<LanguageHeaderHandler>();
		InfrastructureServiceInstaller.AddSourceClient<ParkingBrusselsClient>(services);
		InfrastructureServiceInstaller.AddSourceClient<AddressPointsClient>(services);
		InfrastructureServiceInstaller.AddSourceClient<ParkingRulesClient>(services);
		InfrastructureServiceInstaller.AddSourceClient<MobilityLayersClient>(services);
		InfrastructureServiceInstaller.AddSourceClient<CityDocumentsClient>(services);

		// Transient, like every typed client: one instance per port that uses it, and no state is kept between calls (the official
		// documents are read on every call), so that its lifetime does not matter.
		_ = services.AddHttpClient<ParkingDataApiClient>(InfrastructureServiceInstaller.ConfigureParkingApiClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();

		services.AddSingleton<DataSourceRouter>();
		services.AddTransient<IParkingBrusselsClient>(provider => new ModeSwitchingParkingBrusselsClient(
			provider.GetRequiredService<ParkingBrusselsClient>(), provider.GetRequiredService<ParkingDataApiClient>(), provider.GetRequiredService<DataSourceRouter>()));
		services.AddTransient<IAddressPointsClient>(provider => new ModeSwitchingAddressPointsClient(
			provider.GetRequiredService<AddressPointsClient>(), provider.GetRequiredService<ParkingDataApiClient>(), provider.GetRequiredService<DataSourceRouter>()));
		services.AddTransient<IParkingRulesClient>(provider => new ModeSwitchingParkingRulesClient(
			provider.GetRequiredService<ParkingRulesClient>(), provider.GetRequiredService<ParkingDataApiClient>(), provider.GetRequiredService<DataSourceRouter>()));
		services.AddTransient<IMobilityLayersClient>(provider => new ModeSwitchingMobilityLayersClient(
			provider.GetRequiredService<MobilityLayersClient>(), provider.GetRequiredService<ParkingDataApiClient>(), provider.GetRequiredService<DataSourceRouter>()));
		services.AddTransient<ICityDocumentsClient>(provider => new ModeSwitchingCityDocumentsClient(
			provider.GetRequiredService<CityDocumentsClient>(), provider.GetRequiredService<ParkingDataApiClient>(), provider.GetRequiredService<DataSourceRouter>()));

		// One instance for the whole app: the configuration in force and the load of the kept copy are shared.
		services.AddSingleton<ClientConfigProvider>();
		services.AddSingleton<IClientConfigProvider>(provider => provider.GetRequiredService<ClientConfigProvider>());
		_ = services.AddHttpClient(ClientConfigProvider.ClientName, InfrastructureServiceInstaller.ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
		return services;
	}
	#endregion
}
