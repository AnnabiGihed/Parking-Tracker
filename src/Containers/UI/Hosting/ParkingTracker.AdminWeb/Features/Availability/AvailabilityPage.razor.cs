using System.Globalization;
using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;

namespace ParkingTracker.AdminWeb.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The spot availability page (ADR-0045 section 3): for each of the last 7, 14 or 30 days, how many events the server received,
///              how many it counted and how many segments it published, for the whole region. It never shows a figure per segment, area or
///              account, because a small count can point to one driver.
/// </summary>
public sealed partial class AvailabilityPage : AdminPageBase
{
	#region Static Instances
	/// <summary>
	/// The periods offered, in days; the longest is the number of days the totals are kept.
	/// </summary>
	private static readonly int[] Periods = [7, 14, AvailabilityTotalsResponse.RetentionDays];
	#endregion

	#region Fields
	/// <summary>
	/// The period shown, in days.
	/// </summary>
	private int days = AvailabilityTotalsResponse.RetentionDays;

	/// <summary>
	/// The totals last read, or <see langword="null"/> before the first read or after a failure.
	/// </summary>
	private AvailabilityTotalsResponse? report;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ReloadAsync();
	#endregion

	#region Event Handlers
	/// <summary>
	/// Reads the totals for another period.
	/// </summary>
	/// <param name="selected">The period chosen, in days.</param>
	/// <returns>A task that completes when the totals are up to date.</returns>
	private Task OnDaysChangedAsync(int selected)
	{
		days = selected;
		return ReloadAsync();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the totals of the chosen period.
	/// </summary>
	/// <returns>A task that completes when the totals are up to date.</returns>
	private async Task ReloadAsync()
	{
		report = await LoadAsync(token => Api.GetAvailabilityTotalsAsync(days, token)).ConfigureAwait(true);
	}
	#endregion
}
