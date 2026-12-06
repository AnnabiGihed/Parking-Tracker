using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.Contracts.Features.Admin;

namespace ParkingTracker.AdminWeb.Features.Freshness;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The home page, the freshness board: every coverage area with the status and the age of each source it publishes. A
///              status is a label with an icon, so a stale or failing source stands out without colour. A failure of the API is shown
///              as a notice, with the board it had before left on screen.
/// </summary>
public sealed partial class FreshnessPage : AdminPageBase
{
	#region Fields
	/// <summary>
	/// The areas last read, or <see langword="null"/> before the first read or after a failure.
	/// </summary>
	private AdminAreasResponse? areas;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ReloadAsync();
	#endregion

	#region Event Handlers
	/// <summary>
	/// Reads the areas again.
	/// </summary>
	/// <returns>A task that completes when the board is up to date.</returns>
	private async Task ReloadAsync()
	{
		areas = await LoadAsync(Api.GetAreasAsync).ConfigureAwait(true);
	}
	#endregion
}
