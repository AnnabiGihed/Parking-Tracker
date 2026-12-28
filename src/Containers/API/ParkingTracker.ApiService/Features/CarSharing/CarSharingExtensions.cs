using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;

namespace ParkingTracker.ApiService.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the setting of the shared car.
/// </summary>
public static class CarSharingExtensions
{
	#region Public Methods
	/// <summary>
	/// Binds <see cref="CarSharingOptions"/> and registers the setting.
	/// </summary>
	/// <param name="services">The services.</param>
	/// <param name="configuration">The configuration.</param>
	/// <returns>The same collection, to chain calls.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingCarSharing(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		_ = services.AddOptions<CarSharingOptions>().Bind(configuration.GetSection(CarSharingOptions.SectionName));
		_ = services.AddSingleton<ICarSharingSettings, CarSharingSettings>();
		return services;
	}
	#endregion
}
