using Microsoft.AspNetCore.Components;

namespace ParkingTracker.AdminWeb.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The layout of every page: the title, the navigation, the sign-out button (a plain form post with an antiforgery token,
///              because the sign-out clears the cookie, which a circuit cannot do), the host of the Radzen dialogs and notifications,
///              and the alerts banner above the page.
/// </summary>
public sealed partial class MainLayout : LayoutComponentBase
{
	#region Parameters
	/// <summary>
	/// Gets or sets the values of the sign-out form, cascaded from <see cref="Routes"/>.
	/// </summary>
	[CascadingParameter]
	private SignOutForm SignOut { get; set; } = new(string.Empty, string.Empty);
	#endregion
}
