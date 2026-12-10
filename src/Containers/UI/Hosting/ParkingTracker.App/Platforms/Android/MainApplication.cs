using Android.Content;
using Android.Runtime;
using ParkingTracker.App.Features.Localization;
using ParkingTracker.App.Features.Shared;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.App;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The Android application object: starts the MAUI app through <see cref="MauiProgram"/>. In a build made with
///              <c>-p:EnableTestHooks=true</c> it also turns web view debugging on, before any web view exists, so that the emulator
///              test can find the <c>webview_devtools_remote_&lt;pid&gt;</c> socket. The attribute is written in full because inside
///              this namespace <c>Application</c> would find the sibling namespace <c>ParkingTracker.Application</c>. Before the host is built it
///              also puts the language of the app on the cultures of the process (ADR-0044, section 3): the kept language, else the first
///              language of the phone that the app offers. Every way into the app starts here (the activity, the boot receiver, the alarm
///              receiver, the activity-transition receiver and the location service), so each of them reads the texts in that language.
/// </summary>
[global::Android.App.Application]
public class MainApplication : MauiApplication
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="MainApplication"/> class; Android calls this with the native handle.
	/// </summary>
	/// <param name="handle">The native object.</param>
	/// <param name="ownership">Who owns the native object.</param>
	public MainApplication(IntPtr handle, JniHandleOwnership ownership)
		: base(handle, ownership)
	{
	}
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override void OnCreate()
	{
#if TEST_HOOKS
		Android.Webkit.WebView.SetWebContentsDebuggingEnabled(true);
#endif
		LanguageCulture.Apply(StartLanguage());
		base.OnCreate();
	}

	/// <inheritdoc />
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds the language to start in. The kept language is read with the platform preferences, from the file that <see cref="PreferencesValueStorage"/>
	/// writes, because MAUI <c>Preferences</c> is not ready before the host is built.
	/// </summary>
	/// <returns>The kept language, or the first language of the phone that the app offers, or the default.</returns>
	private AppLanguage StartLanguage()
	{
		var code = GetSharedPreferences(PreferencesValueStorage.SharedName, FileCreationMode.Private)?.GetString(SettingsJson.LanguageKey, null);
		var kept = AppLanguage.Parse(code);
		return kept.IsSuccess ? kept.Value : PhoneLanguage.Default(new AndroidPhoneLocales());
	}
	#endregion
}
