using AndroidX.Core.View;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.ViewModels.Features.Appearance;
using MauiApplication = Microsoft.Maui.Controls.Application;
using MauiPage = Microsoft.Maui.Controls.Page;

namespace ParkingTracker.App.Features.Appearance;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IStatusBarStyle"/> of the phone. The app draws edge to edge and keeps the top edge out of the system bar, so
///              the colour behind the status bar is the background of the page of the window: this gives it the page colour of the scheme
///              in use (<c>--bg</c> in <c>Shared/wwwroot/css/style.css</c>) and sets the icons of the bar dark on the light colour and light
///              on the dark one. A choice of "follow the phone" is resolved from the scheme of the phone, and applied again when the
///              phone changes it. The work runs on the main thread, because the page and the window are views.
/// </summary>
public sealed class AndroidStatusBarStyle : IStatusBarStyle
{
	#region Constants
	/// <summary>
	/// The page colour of the light scheme; it matches <c>--bg</c>.
	/// </summary>
	private const string LightBackground = "#FFFFFF";

	/// <summary>
	/// The page colour of the dark scheme; it matches <c>--bg</c> in the dark values.
	/// </summary>
	private const string DarkBackground = "#0B1220";
	#endregion

	#region Fields
	/// <summary>
	/// The choice that was applied last, which a change of the phone's scheme applies again.
	/// </summary>
	private AppearanceMode mode = AppearanceMode.FollowPhone;

	/// <summary>
	/// Whether the change of the phone's scheme is listened to.
	/// </summary>
	private bool listening;
	#endregion

	#region Public Methods
	/// <summary>
	/// Gives the page colour of a scheme.
	/// </summary>
	/// <param name="dark">Whether the scheme is the dark one.</param>
	/// <returns>The colour.</returns>
	public static Color BackgroundFor(bool dark) => Color.FromArgb(dark ? DarkBackground : LightBackground);

	/// <summary>
	/// Tells whether a choice means the dark scheme right now.
	/// </summary>
	/// <param name="mode">The choice of the user.</param>
	/// <param name="phone">The scheme of the phone, which a choice of "follow the phone" uses.</param>
	/// <returns><see langword="true"/> for the dark scheme.</returns>
	public static bool IsDark(AppearanceMode mode, AppTheme phone)
	{
		return mode switch
		{
			AppearanceMode.Dark => true,
			AppearanceMode.Light => false,
			_ => phone == AppTheme.Dark,
		};
	}
	#endregion

	#region IStatusBarStyle Implementation
	/// <inheritdoc />
	public void Apply(AppearanceMode mode)
	{
		this.mode = mode;
		MainThread.BeginInvokeOnMainThread(ApplyOnMainThread);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Colours the page behind the status bar and sets the icons, from the choice applied last.
	/// </summary>
	private void ApplyOnMainThread()
	{
		if (MauiApplication.Current is not { } application)
		{
			return;
		}

		if (!listening)
		{
			listening = true;
			application.RequestedThemeChanged += OnPhoneThemeChanged;
		}

		var dark = IsDark(mode, application.RequestedTheme);
		if (application.Windows.Count > 0 && application.Windows[0].Page is MauiPage page)
		{
			page.BackgroundColor = BackgroundFor(dark);
		}

		if (Platform.CurrentActivity?.Window is { } window && WindowCompat.GetInsetsController(window, window.DecorView) is { } controller)
		{
			controller.AppearanceLightStatusBars = !dark;
		}
	}

	/// <summary>
	/// Applies the choice again when the phone changes its scheme, which matters only while the choice follows the phone.
	/// </summary>
	/// <param name="sender">The application.</param>
	/// <param name="e">The new scheme of the phone.</param>
	private void OnPhoneThemeChanged(object? sender, AppThemeChangedEventArgs e)
	{
		if (mode == AppearanceMode.FollowPhone)
		{
			ApplyOnMainThread();
		}
	}
	#endregion
}
