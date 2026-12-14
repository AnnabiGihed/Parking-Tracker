using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ProfileSync.Abstractions;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the stores of the account resources (ADR-0043) as the ports the screens use, and the move that retires the device stores.
///              The host registers <see cref="DeviceSettingsStore"/>, <see cref="DevicePlacesStore"/> and <see cref="DeviceVehicleStore"/> as concrete
///              types first: they stay as the readers of the old local data and as the answer while the flag <c>accountResources</c> is off. Removing
///              them is the follow-up F-A of the ADR.
/// </summary>
public static class AccountResourceServiceCollectionExtensions
{
	#region Public Methods
	/// <summary>
	/// Registers <see cref="ISettingsStore"/>, <see cref="IPlacesStore"/>, <see cref="IVehicleStore"/> and <see cref="IAccountMove"/>.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Needs <see cref="DeviceSettingsStore"/>, <see cref="DevicePlacesStore"/>, <see cref="DeviceVehicleStore"/>, <see cref="DeviceDataResetNotice"/>,
	/// <see cref="IKeyValueStorage"/> (the preferences), <see cref="ILocalDataRemover"/>, <see cref="IProfileLocalStore"/>, the clients of the account
	/// resources, <see cref="IPreferencesClient"/>, <see cref="IReferenceData"/>, <see cref="IClientConfigProvider"/> and <see cref="TimeProvider"/>.
	/// </remarks>
	public static IServiceCollection AddAccountResourceStores(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddSingleton(provider => new AccountResourcesSwitch(
			provider.GetRequiredService<IClientConfigProvider>(),
			provider.GetRequiredService<IKeyValueStorage>()));
		services.TryAddSingleton(provider => new SessionResource(
			provider.GetRequiredService<IParkingSessionClient>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<ILogger<SessionResource>>()));
		services.AddSingleton<IPendingWriteFlusher>(provider => (ApiSettingsStore)provider.GetRequiredService<ISettingsStore>());
		services.AddSingleton<ISettingsStore>(provider => new ApiSettingsStore(
			provider.GetRequiredService<DeviceSettingsStore>(),
			provider.GetRequiredService<ICardClient>(),
			provider.GetRequiredService<IPreferencesClient>(),
			provider.GetRequiredService<SessionResource>(),
			provider.GetRequiredService<IReferenceData>(),
			provider.GetRequiredService<AccountResourcesSwitch>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<DeviceDataResetNotice>()));
		services.AddSingleton<IPlacesStore>(provider => new ApiPlacesStore(
			provider.GetRequiredService<DevicePlacesStore>(),
			provider.GetRequiredService<IPlacesClient>(),
			provider.GetRequiredService<AccountResourcesSwitch>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<DeviceDataResetNotice>()));
		services.AddSingleton<IVehicleStore>(provider => new ApiVehicleStore(
			provider.GetRequiredService<DeviceVehicleStore>(),
			provider.GetRequiredService<IVehicleClient>(),
			provider.GetRequiredService<AccountResourcesSwitch>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<DeviceDataResetNotice>()));
		services.AddSingleton<IAccountMove>(provider => new AccountMove(
			provider.GetRequiredService<IProfileLocalStore>(),
			provider.GetRequiredService<DeviceSettingsStore>(),
			provider.GetRequiredService<ICardClient>(),
			provider.GetRequiredService<IVehicleClient>(),
			provider.GetRequiredService<IPlacesClient>(),
			provider.GetRequiredService<IParkingSessionClient>(),
			provider.GetRequiredService<IKeyValueStorage>(),
			provider.GetRequiredService<IPreferencesClient>(),
			provider.GetRequiredService<ILocalDataRemover>(),
			provider.GetRequiredService<DeviceDataResetNotice>(),
			provider.GetRequiredService<ILogger<AccountMove>>()));
		return services;
	}
	#endregion
}
