using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Infrastructure.Features.PaidHours;
using ParkingTracker.Infrastructure.Features.Sectors;
using ParkingTracker.Infrastructure.Features.Zones;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

namespace ParkingTracker.Infrastructure;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the phone's own source clients, the five ports of the decision engine implemented against the live upstream
///              services, with their reference data and time limits. The clients stay internal; a host that wants the phone's engine
///              (the installer of the app, the shadow comparison) calls this one method and resolves the ports.
/// </summary>
public static class UpstreamSourceClientsExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers the five source clients, the time limits and the reference data of the phone.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddUpstreamSourceClients(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddSingleton<IReferenceData, ReferenceDataProvider>();
		_ = services.AddSingleton(SourceTimeouts.Default);
		InfrastructureServiceInstaller.AddSourceClient<IParkingBrusselsClient, ParkingBrusselsClient>(services);
		InfrastructureServiceInstaller.AddSourceClient<IAddressPointsClient, AddressPointsClient>(services);
		InfrastructureServiceInstaller.AddSourceClient<IParkingRulesClient, ParkingRulesClient>(services);
		InfrastructureServiceInstaller.AddSourceClient<IMobilityLayersClient, MobilityLayersClient>(services);
		InfrastructureServiceInstaller.AddSourceClient<ICityDocumentsClient, CityDocumentsClient>(services);
		return services;
	}
	#endregion
}
