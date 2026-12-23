using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;

namespace ParkingTracker.ApiService.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the switch of the occupied parking spaces in the API host (ADR-0054).
/// </summary>
public static class OccupiedSpacesExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers the settings.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration with the OccupiedSpaces section.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingOccupiedSpaces(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		_ = services.AddOptions<OccupiedSpacesOptions>().Bind(configuration.GetSection(OccupiedSpacesOptions.SectionName));
		_ = services.AddSingleton<IOccupiedSpaceSettings, OccupiedSpaceSettings>();
		return services;
	}
	#endregion
}
