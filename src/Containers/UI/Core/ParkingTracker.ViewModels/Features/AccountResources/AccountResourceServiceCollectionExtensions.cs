using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Features.OccupiedSpaces;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the stores of the account resources (ADR-0043) as the ports the screens use: the card, the parked car, the layers,
///              the appearance and the navigation app, the places and the vehicle all come from the server and are held in memory only.
/// </summary>
public static class AccountResourceServiceCollectionExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers <see cref="ISettingsStore"/>, <see cref="IPlacesStore"/> and <see cref="IVehicleStore"/>.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Needs <see cref="AccountDataResetNotice"/>, <see cref="IKeyValueStorage"/> (the preferences of the phone, for the device state), the
	/// clients of the account resources, <see cref="IPreferencesClient"/>, <see cref="IReferenceData"/> and <see cref="TimeProvider"/>.
	/// </remarks>
	public static IServiceCollection AddAccountResourceStores(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddSingleton(provider => new SessionResource(
			provider.GetRequiredService<IParkingSessionClient>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<ILogger<SessionResource>>(),
			provider.GetService<ICarShareStore>()));
		services.AddSingleton<IPendingWriteFlusher>(provider => (ApiSettingsStore)provider.GetRequiredService<ISettingsStore>());
		services.AddSingleton<ISettingsStore>(provider => new ApiSettingsStore(
			provider.GetRequiredService<IKeyValueStorage>(),
			provider.GetRequiredService<ICardClient>(),
			provider.GetRequiredService<IPreferencesClient>(),
			provider.GetRequiredService<SessionResource>(),
			provider.GetRequiredService<IReferenceData>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<AccountDataResetNotice>()));

		// One instance: it remembers the consent that was read, and tells the sender to drop what waits when the consent or the account changes.
		services.AddSingleton<IAvailabilityConsent>(provider => new AvailabilityConsentStore(
			provider.GetRequiredService<IPreferencesClient>(),
			provider.GetRequiredService<AccountDataResetNotice>()));
		services.AddSingleton<IOccupiedSpaceConsent>(provider => new OccupiedSpaceConsentStore(
			provider.GetRequiredService<IPreferencesClient>(),
			provider.GetRequiredService<AccountDataResetNotice>()));
		services.AddSingleton<IPlacesStore>(provider => new ApiPlacesStore(
			provider.GetRequiredService<IPlacesClient>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<AccountDataResetNotice>()));
		services.AddSingleton<IVehicleStore>(provider => new ApiVehicleStore(
			provider.GetRequiredService<IVehicleClient>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<AccountDataResetNotice>()));
		return services;
	}
	#endregion
}
