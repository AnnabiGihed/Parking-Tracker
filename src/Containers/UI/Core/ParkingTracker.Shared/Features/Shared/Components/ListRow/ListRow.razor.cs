using Microsoft.AspNetCore.Components;

namespace ParkingTracker.Shared.Features.Shared.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of a list (ui-design.md section 4.4): a leading icon, a title with an optional secondary line and an optional note (a warning unless a tone is given), and a chevron
///              when the row opens something. The whole row is one button at least 56 px high; an extra control such as an edit
///              button can follow it. Rows are separated by a hairline, not drawn as cards. A destructive row (sign out, delete) is
///              drawn in the pay colour. The caller wraps the rows in a <c>ul</c>.
/// </summary>
public sealed partial class ListRow : ComponentBase
{
	#region Parameters
	/// <summary>
	/// Gets or sets the id of the button of the row, or <see langword="null"/> for none.
	/// </summary>
	[Parameter]
	public string? Id { get; set; }

	/// <summary>
	/// Gets or sets the name of the leading icon.
	/// </summary>
	[Parameter]
	public string IconName { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the title of the row.
	/// </summary>
	[Parameter]
	public string Title { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the secondary line, or an empty text for none.
	/// </summary>
	[Parameter]
	public string Subtitle { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets a line shown below the secondary line, or <see langword="null"/> for none. It is drawn as a warning unless
	/// <see cref="NoteTone"/> is given.
	/// </summary>
	[Parameter]
	public string? Note { get; set; }

	/// <summary>
	/// Gets or sets the tone of the note (<c>free</c>, <c>pay</c>, <c>check</c> or <c>unknown</c>), so that good news is not drawn as a
	/// warning; <see langword="null"/> keeps the warning colour.
	/// </summary>
	[Parameter]
	public string? NoteTone { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the secondary line is a warning.
	/// </summary>
	[Parameter]
	public bool IsWarning { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the row is destructive.
	/// </summary>
	[Parameter]
	public bool IsDestructive { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the row shows a chevron because it opens something.
	/// </summary>
	[Parameter]
	public bool ShowChevron { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the row is disabled.
	/// </summary>
	[Parameter]
	public bool Disabled { get; set; }

	/// <summary>
	/// Gets or sets the callback raised when the row is tapped.
	/// </summary>
	[Parameter]
	public EventCallback OnClick { get; set; }

	/// <summary>
	/// Gets or sets an extra control shown after the row, such as an edit button.
	/// </summary>
	[Parameter]
	public RenderFragment? Trailing { get; set; }
	#endregion
}
