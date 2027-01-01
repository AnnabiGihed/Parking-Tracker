using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.Appearance;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.CarSharing;
using ParkingTracker.ViewModels.Features.FirstRun;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Navigation;
using ParkingTracker.ViewModels.Features.OccupiedSpaces;
using ParkingTracker.ViewModels.Features.ParkingDetection;
using ParkingTracker.ViewModels.Features.Payment;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Navigation;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using ParkingTracker.ViewModels.Features.Vehicles;
using Pivot.Framework.Tools.DependencyInjection.Abstractions;

namespace ParkingTracker.ViewModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Registers the view models of the screens, called from the composition root. The view models are scoped: a
///              Blazor Hybrid app has one scope for its whole life, so every screen shares the same instance of each.
/// </summary>
public sealed class UiServiceInstaller : IServiceInstaller
{
	#region IServiceInstaller Implementation
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public void Install(IServiceCollection services, IConfiguration configuration, bool includeConventionBasedRegistration = true)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		services.TryAddSingleton(TimeProvider.System);

		// A singleton, unlike the view models: the host asks it when the back button is pressed, outside the Blazor scope.
		services.TryAddSingleton<IBackNavigation, BackNavigation>();
		services.AddScoped<ToastViewModel>();
		services.AddScoped<ShellViewModel>();
		services.AddScoped<LaunchRequestRouter>();
		services.AddScoped<LocationPermissionViewModel>();
		services.AddScoped<FirstRunViewModel>();
		services.AddScoped<CardViewModel>();
		services.AddScoped<NearestSpotViewModel>();
		services.AddScoped<SpotCheckViewModel>();
		services.AddScoped<SearchViewModel>();

		// Singletons: the store of the parked car, outside the Blazor scope, must see the same side of a shared car as the screens.
		services.TryAddSingleton<ICarShareStore, CarShareStore>();
		services.TryAddSingleton<CarShareRoleChange>();
		services.AddScoped<CarShareViewModel>();
		services.AddScoped<CarViewModel>();
		services.AddScoped<SpaceChoiceViewModel>();
		services.AddScoped<PlacesViewModel>();
		services.AddScoped<PlacePickerViewModel>();
		services.AddScoped<FavouritesViewModel>();
		services.AddScoped<VehicleViewModel>();
		services.AddScoped<AccountDataReset>();

		services.AddScoped<AccountViewModel>();
		services.AddScoped<SignInViewModel>();
		services.AddScoped<ParkedOnScreenResponder>();
		services.AddScoped<DroveAwayOnScreenResponder>();
		services.AddScoped<MapLayersViewModel>();
		services.AddScoped<AvailabilityLayerViewModel>();
		services.AddScoped<AvailabilitySharingViewModel>();
		services.AddScoped<OccupiedSpacesLayerViewModel>();
		services.AddScoped<OccupiedSpaceSharingViewModel>();
		services.AddScoped<LayersSheetViewModel>();
		services.AddScoped<AppearanceViewModel>();
		services.AddScoped<DetectionDiagnosticsViewModel>();

		// One instance behind two names: the Account tab and the shell use the view model, the sign-in and the triggers the rule.
		services.AddScoped<LanguageViewModel>();
		services.AddScoped<ILanguageSync>(provider => provider.GetRequiredService<LanguageViewModel>());
		services.AddScoped<NavigationAppViewModel>();
		services.AddScoped<PlaceVerdictsViewModel>();
		AddSpotDetails(services);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers the spot details sheet with its payment buttons and the timer offered after a payment.
	/// </summary>
	/// <param name="services">The service collection.</param>
	private static void AddSpotDetails(IServiceCollection services)
	{
		services.AddScoped<SpotDetailsViewModel>();
		services.AddScoped<TimerOfferViewModel>();
		services.AddScoped<PayAppsViewModel>();
	}
	#endregion
}
