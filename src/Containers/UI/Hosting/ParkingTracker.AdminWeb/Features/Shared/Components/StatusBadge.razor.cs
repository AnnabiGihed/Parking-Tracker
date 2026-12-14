using System.Globalization;
using Microsoft.AspNetCore.Components;
using ParkingTracker.AdminWeb.Resources;

namespace ParkingTracker.AdminWeb.Features.Shared.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Shows a status as a label (in the language of the app) and an icon, with a colour class on top: Fresh, Succeeded and Published are good; Stale,
///              Running, Staged and Degraded are waiting or weaker; Failing, Failed, Rejected and Abandoned are bad; Missing and any
///              word it does not know are neutral. The status is never carried by colour alone, so it reads the same in grey scale.
/// </summary>
public sealed partial class StatusBadge : ComponentBase
{
	#region Static Instances
	/// <summary>
	/// The icon and the colour class of each known status.
	/// </summary>
	private static readonly Dictionary<string, StatusLook> Looks = new(StringComparer.OrdinalIgnoreCase)
	{
		["Fresh"] = new("check_circle", "status-good"),
		["Succeeded"] = new("check_circle", "status-good"),
		["Published"] = new("check_circle", "status-good"),
		["Healthy"] = new("check_circle", "status-good"),
		["Stale"] = new("schedule", "status-weak"),
		["Running"] = new("sync", "status-weak"),
		["Staged"] = new("hourglass_empty", "status-weak"),
		["Validated"] = new("task_alt", "status-weak"),
		["Degraded"] = new("warning", "status-weak"),
		["Superseded"] = new("history", "status-neutral"),
		["Failing"] = new("error", "status-bad"),
		["Failed"] = new("error", "status-bad"),
		["Rejected"] = new("block", "status-bad"),
		["Abandoned"] = new("cancel", "status-bad"),
		["Missing"] = new("help", "status-neutral"),
	};
	#endregion

	#region Parameters
	/// <summary>
	/// Gets or sets the status word, shown as the label.
	/// </summary>
	[Parameter]
	[EditorRequired]
	public string Status { get; set; } = string.Empty;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the icon and the colour class of the status.
	/// </summary>
	private StatusLook Look => Looks.TryGetValue(Status, out var look) ? look : new StatusLook("info", "status-neutral");

	/// <summary>
	/// Gets the label: the status in the language of the app, or the word as the API sent it when the status has no text.
	/// </summary>
	private string Label => StatusTexts.ResourceManager.GetString(Status, CultureInfo.CurrentUICulture) ?? Status;
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The look of a status: its icon and its colour class.
	/// </summary>
	/// <param name="Icon">The Material Symbols name of the icon.</param>
	/// <param name="Css">The colour class.</param>
	private sealed record StatusLook(string Icon, string Css);
	#endregion
}
