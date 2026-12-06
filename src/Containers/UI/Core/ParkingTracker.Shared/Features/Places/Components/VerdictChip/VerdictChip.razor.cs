using Microsoft.AspNetCore.Components;
using ParkingTracker.ViewModels.Features.Places;

namespace ParkingTracker.Shared.Features.Places.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The verdict chip on the row of a saved place (ui-design.md sections 4.5 and 5.4): free, pay, check or "Can't check"
///              in the tone of the verdict banner, or a small spinner while the answer is read. It draws nothing for a
///              place that was not decided.
/// </summary>
public sealed partial class VerdictChip : ComponentBase
{
	#region Parameters
	/// <summary>
	/// Gets or sets the chip to show, or <see langword="null"/> for none.
	/// </summary>
	[Parameter]
	public PlaceVerdict? Verdict { get; set; }
	#endregion
}
