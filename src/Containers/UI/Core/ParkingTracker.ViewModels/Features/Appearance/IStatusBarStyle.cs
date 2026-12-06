using ParkingTracker.Domain.Features.Appearance.ValueObjects;

namespace ParkingTracker.ViewModels.Features.Appearance;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the bar of the phone above the app (the Android status bar): its colour and the colour of its icons must follow
///              the colour scheme of the app, which the web page cannot change. The host implements it; the shell calls it whenever the
///              choice is read or changed.
/// </summary>
public interface IStatusBarStyle
{
	#region Methods
	/// <summary>
	/// Gives the bar the page colour of the scheme in use, with dark icons on a light bar and light icons on a dark one.
	/// </summary>
	/// <param name="mode">The choice of the user; <see cref="AppearanceMode.FollowPhone"/> uses the scheme of the phone.</param>
	void Apply(AppearanceMode mode);
	#endregion
}
