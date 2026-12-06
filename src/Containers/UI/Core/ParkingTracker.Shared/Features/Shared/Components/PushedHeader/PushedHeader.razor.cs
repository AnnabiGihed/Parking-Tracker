using Microsoft.AspNetCore.Components;

namespace ParkingTracker.Shared.Features.Shared.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The header of a view pushed inside a tab (ui-design.md section 5.5): a back arrow and the title. The arrow does what the
///              back button of the phone does, so the caller handles both the same way.
/// </summary>
public sealed partial class PushedHeader : ComponentBase
{
	#region Parameters
	/// <summary>
	/// Gets or sets the title of the pushed view.
	/// </summary>
	[Parameter]
	public string Title { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the callback raised when the back arrow is tapped.
	/// </summary>
	[Parameter]
	public EventCallback OnBack { get; set; }
	#endregion
}
