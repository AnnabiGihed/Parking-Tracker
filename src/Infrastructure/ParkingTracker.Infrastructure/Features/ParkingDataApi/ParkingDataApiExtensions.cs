using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Infrastructure.Features.Accounts;
using ParkingTracker.Infrastructure.Features.ClientConfig;
using ParkingTracker.Infrastructure.Features.Sectors;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Features.Zones;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

namespace ParkingTracker.Infrastructure.Features.ParkingDataApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers what the phone needs to read its parking data (ADR-0043 section 3): the parking data API client behind the five
///              source ports of the decision engine, the upstream client of the maille options (see <see cref="ApiParkingBrusselsClient"/>),
///              and the configuration provider. The shadow comparison does not call this; it keeps the ports on the upstream clients
///              (<see cref="UpstreamSourceClientsExtensions.AddUpstreamSourceClients"/>). The host provides <see cref="IAppVersion"/>.
/// </summary>
internal static class ParkingDataApiExtensions
{
	#region Constants
	/// <summary>
	/// The limit of time of a call to the parking data API, in seconds (ADR-0043 section 3); the account clients keep 20.
	/// </summary>
	public const int ParkingApiTimeoutSeconds = 12;
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the API client behind the source ports and the configuration provider.
	/// </summary>
	/// <param name="services">The service collection; the account clients must be registered as well.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingDataApiClients(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		_ = services.AddSingleton(SourceTimeouts.Default);
		services.TryAddTransient<LanguageHeaderHandler>();
		InfrastructureServiceInstaller.AddSourceClient<ParkingBrusselsClient>(services);
		_ = services.AddHttpClient<ParkingDataApiClient>(InfrastructureServiceInstaller.ConfigureParkingApiClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();

		// Transient, like every typed client: one instance per port that uses it, and no state is kept between calls (the official
		// documents are read on every call), so that its lifetime does not matter.
		services.AddTransient<IParkingBrusselsClient>(provider => new ApiParkingBrusselsClient(provider.GetRequiredService<ParkingDataApiClient>(), provider.GetRequiredService<ParkingBrusselsClient>()));
		services.AddTransient<IAddressPointsClient>(provider => provider.GetRequiredService<ParkingDataApiClient>());
		services.AddTransient<IParkingRulesClient>(provider => provider.GetRequiredService<ParkingDataApiClient>());
		services.AddTransient<IMobilityLayersClient>(provider => provider.GetRequiredService<ParkingDataApiClient>());
		services.AddTransient<ICityDocumentsClient>(provider => provider.GetRequiredService<ParkingDataApiClient>());

		// One instance for the whole app: the configuration in force is shared.
		services.AddSingleton<ClientConfigProvider>();
		services.AddSingleton<IClientConfigProvider>(provider => provider.GetRequiredService<ClientConfigProvider>());
		_ = services.AddHttpClient(ClientConfigProvider.ClientName, InfrastructureServiceInstaller.ConfigureAccountClient).AddHttpMessageHandler<LanguageHeaderHandler>().AddHttpMessageHandler<AuthenticatedHandler>();
		return services;
	}
	#endregion
}
