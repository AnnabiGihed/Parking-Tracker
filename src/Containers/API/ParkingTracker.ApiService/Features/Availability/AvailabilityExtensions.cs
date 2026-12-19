using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Services;

namespace ParkingTracker.ApiService.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers spot availability in the API host (ADR-0045): its settings (the kill switch; the minimum app version comes from the client configuration, which the host validates), the in-memory contribution ledger and
///              published state as singletons, and the hosted service that publishes at each bucket boundary. They live in the API host only,
///              because the ledger and the state are memory of one process and the API runs as one instance.
/// </summary>
public static class AvailabilityExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers the settings, the ledger, the published state and the publisher.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration with the Availability section.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingAvailability(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		_ = services.AddOptions<AvailabilityOptions>().Bind(configuration.GetSection(AvailabilityOptions.SectionName));
		_ = services.AddSingleton<IAvailabilitySettings, AvailabilitySettings>();
		_ = services.AddSingleton<IContributionLedger, ContributionLedger>();
		_ = services.AddSingleton<IPublishedAvailability, PublishedAvailabilityState>();
		_ = services.AddHostedService<AvailabilityPublisherService>();
		return services;
	}
	#endregion
}
