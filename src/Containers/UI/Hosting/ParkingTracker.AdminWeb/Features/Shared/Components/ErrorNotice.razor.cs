using Microsoft.AspNetCore.Components;

namespace ParkingTracker.AdminWeb.Features.Shared.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Shows the failure of a call to the API as a notice with an icon and the words, announced to screen readers as an alert.
///              It shows nothing while the message is empty, so a page can always render it.
/// </summary>
public sealed partial class ErrorNotice : ComponentBase
{
	#region Parameters
	/// <summary>
	/// Gets or sets the message to show; empty or <see langword="null"/> shows nothing.
	/// </summary>
	[Parameter]
	public string? Message { get; set; }
	#endregion
}
