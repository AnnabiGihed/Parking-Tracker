using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.Contracts.Features.Admin;

namespace ParkingTracker.AdminWeb.Features.Alerts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The alerts page: the open problems of the pipeline (a source that is not fresh, a job that failed with no later success,
///              a rejected dataset that waits for a decision), each with its kind, area, source or job, detail and age. A failure of the
///              API is shown as a notice.
/// </summary>
public sealed partial class AlertsPage : AdminPageBase
{
	#region Fields
	/// <summary>
	/// The alerts last read, or <see langword="null"/> before the first read or after a failure.
	/// </summary>
	private AdminAlertsResponse? alerts;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ReloadAsync();
	#endregion

	#region Event Handlers
	/// <summary>
	/// Reads the alerts again.
	/// </summary>
	/// <returns>A task that completes when the page is up to date.</returns>
	private async Task ReloadAsync()
	{
		alerts = await LoadAsync(Api.GetAlertsAsync).ConfigureAwait(true);
	}
	#endregion
}
