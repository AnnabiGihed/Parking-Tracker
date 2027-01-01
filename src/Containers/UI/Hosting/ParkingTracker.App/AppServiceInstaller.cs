using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Devices;
using ParkingTracker.App.Features.Accounts;
using ParkingTracker.App.Features.Appearance;
using ParkingTracker.App.Features.Cards;
using ParkingTracker.App.Features.Localization;
using ParkingTracker.App.Features.ParkingDetection;
using ParkingTracker.App.Features.Shared;
using ParkingTracker.App.Features.SpotDecisions;
using ParkingTracker.App.Features.Widget;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Cards.Abstractions;
using ParkingTracker.Application.Features.Cars.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Infrastructure.Features.Accounts;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.Appearance;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Tools.DependencyInjection.Abstractions;
#if TEST_HOOKS
using ParkingTracker.App.Features.Shared.TestHooks;
using ParkingTracker.ViewModels.Features.Shared.TestHooks;
#endif

namespace ParkingTracker.App;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Registers what only the phone can provide: the implementations of the device ports of the Application layer
///              (position, permissions, links, card photo text, connection, the device state in the preferences, notifications, alarms, the
///              background service of the parking alerts, whether the app is on screen, the home screen widget, Google sign-in, the stored session tokens and the app
///              version) and the helpers that join phone events to the view models. They are
///              registered by hand, not by convention, because each one is tied to the platform.
/// </summary>
public sealed class AppServiceInstaller : IServiceInstaller
{
	#region IServiceInstaller Implementation
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public void Install(IServiceCollection services, IConfiguration configuration, bool includeConventionBasedRegistration = true)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		services.TryAddSingleton(TimeProvider.System);
		AddStorage(services);
		AddDeviceServices(services);
		AddAccountServices(services);

#if TEST_HOOKS
		// Scoped like the view models it reads, so that the hooks see the same card line the screen shows.
		services.AddScoped<TestHookService>();
		services.AddSingleton<ParkingDetectionHooks>();

		// The session and data source hooks; their names exist only in a build made with the test hooks.
		services.AddSingleton<SessionTestHooks>();
#endif
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers the preferences of the phone, the notice that makes the stores forget an account, the stores of the account resources
	/// (ADR-0043) and the one-time deletion of the data that earlier releases kept on the phone.
	/// </summary>
	/// <param name="services">The service collection.</param>
	private static void AddStorage(IServiceCollection services)
	{
		// The phone keeps no database and no driver data (ADR-0043): the card, the places, the vehicle, the parked car and the preferences
		// of the account come from the API and are held in memory. The preferences keep only the device state of section 4.
		services.AddSingleton<IKeyValueStorage>(new PreferencesValueStorage());
		services.AddSingleton<AccountDataResetNotice>();
		services.AddAccountResourceStores();

		// The data of the earlier releases (the device database, its key, the web storage of the first version and the old keys) is deleted
		// once, at the first start of this release.
		services.AddSingleton<ILeftoverPlatformData, AndroidLeftoverData>();
		services.AddSingleton(provider => new LeftoverDataCleanup(
			provider.GetRequiredService<ILeftoverPlatformData>(),
			new SecureValueStorage(provider.GetRequiredService<ILogger<SecureValueStorage>>()),
			provider.GetRequiredService<IKeyValueStorage>(),
			provider.GetRequiredService<ILogger<LeftoverDataCleanup>>()));
	}

	/// <summary>
	/// Registers the services of the phone: location, permissions, links, the card reader, the status bar, parking alerts, visibility, connection and
	/// vibration.
	/// </summary>
	/// <param name="services">The service collection.</param>
	private static void AddDeviceServices(IServiceCollection services)
	{
		services.AddSingleton<ILocationTracker, FusedLocationTracker>();
		services.AddSingleton<ILocationPermissions, MauiLocationPermissions>();
		services.AddSingleton<ILinkLauncher, MauiLinkLauncher>();
		services.AddSingleton<ISensitiveClipboard, AndroidSensitiveClipboard>();
		services.AddSingleton<ICardTextReader, MlKitCardTextReader>();

		// The colours of the status bar follow the colour scheme of the app.
		services.AddSingleton<IStatusBarStyle, AndroidStatusBarStyle>();

		// The language (ADR-0044): the copy kept in the plain preferences, the languages of the system, and what the phone does when it changes.
		services.AddSingleton<ILanguageStore>(_ => new LanguageStore(new PreferencesValueStorage()));
		services.AddSingleton<IPhoneLocales, AndroidPhoneLocales>();
		services.AddSingleton<ILanguageApplier, AndroidLanguageApplier>();

		// The "Notifications" row of the Account tab opens the notification settings of the phone.
		services.AddSingleton<INotificationSettings, AndroidNotificationSettings>();

		// The home screen widget of the parked car (ADR-0057).
		services.AddSingleton<IParkedCarWidget, AndroidParkedCarWidget>();

		// Parking alerts (ADR-0002): notifications, exact alarms for the timer and the foreground service. Singletons, because the
		// service and the receivers live outside the scope of the web view and reach them from the root provider.
		services.AddSingleton<INotifier, AndroidNotifier>();
		services.AddSingleton<IAlarmScheduler, AndroidAlarmScheduler>();
		services.AddSingleton<IActivityRecognitionPermissions, MauiActivityRecognitionPermissions>();
		services.AddSingleton<ParkingServiceState>();
		services.AddSingleton<IParkingWatchService, AndroidParkingWatchService>();

		// One instance behind two names: the application records the visibility, the Application layer reads it.
		services.AddSingleton<AppVisibility>();
		services.AddSingleton<IAppVisibility>(provider => provider.GetRequiredService<AppVisibility>());

		// One instance behind two names: the relay needs the change event, the view models the port.
		services.AddSingleton<ConnectivityNetworkStatus>();
		services.AddSingleton<INetworkStatus>(provider => provider.GetRequiredService<ConnectivityNetworkStatus>());
		services.AddSingleton<AppResumeNotifier>();
		services.AddSingleton<LaunchRequests>();
		services.AddSingleton<ILaunchRequests>(provider => provider.GetRequiredService<LaunchRequests>());
		services.TryAddSingleton<IVibration>(Vibration.Default);
		services.AddSingleton<CoverageVibrator>();
	}

	/// <summary>
	/// Registers what the sign-in needs from the phone: the address of the API of this build, the encrypted store of the session tokens
	/// and Google sign-in through Credential Manager (ADR-0014, ADR-0015). The session client itself is registered by the Infrastructure layer.
	/// </summary>
	/// <param name="services">The service collection.</param>
	private static void AddAccountServices(IServiceCollection services)
	{
		// Replaces the production address the Infrastructure layer registers by default.
		services.AddSingleton(new SessionApiSettings(new Uri(SignInConfiguration.ApiBaseUrl)));

		// The tokens live in the Android keystore storage.
		services.AddSingleton<ISessionTokenStore>(provider => new SecureSessionTokenStore(
			new SecureValueStorage(provider.GetRequiredService<ILogger<SecureValueStorage>>())));
		services.AddSingleton<IGoogleSignIn>(provider => new CredentialManagerGoogleSignIn(
			SignInConfiguration.GoogleWebClientId,
			provider.GetRequiredService<ILogger<CredentialManagerGoogleSignIn>>()));

		// What the client configuration needs from the phone: the version of the app, which the minimum version of the server is compared
		// with. The last answer of the server is not kept on the phone (ADR-0043).
		services.AddSingleton<IAppVersion, MauiAppVersion>();
	}
	#endregion
}
