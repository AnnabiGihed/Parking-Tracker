using System.Runtime.CompilerServices;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Infrastructure.PublishedDecisions;

namespace ParkingTracker.ApiService.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the setting of the shared car and, while it is on, the engine that answers for it.
/// </summary>
public static class CarSharingExtensions
{
	#region Public Methods
	/// <summary>
	/// Binds <see cref="CarSharingOptions"/> and registers the setting. Only while sharing is on is the decision engine registered,
	/// so that a server with sharing off never loads it.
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
		if (configuration.GetSection(CarSharingOptions.SectionName).Get<CarSharingOptions>()?.Enabled == true)
		{
			AddEngine(services);
		}

		return services;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers the engine. Not inlined, so that the engine's assembly is only loaded when this runs.
	/// </summary>
	/// <param name="services">The services.</param>
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void AddEngine(IServiceCollection services)
	{
		_ = services.AddScoped<IPublishedDecisionEngine, PublishedDecisionEngine>();
	}
	#endregion
}
