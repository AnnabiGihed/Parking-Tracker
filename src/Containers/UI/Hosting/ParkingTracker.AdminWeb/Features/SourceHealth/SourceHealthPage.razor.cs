using System.Globalization;
using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.Contracts.Features.Admin;

namespace ParkingTracker.AdminWeb.Features.SourceHealth;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The source health page: for each upstream source with a fetch in the last 7, 30 or 90 days, how many fetches, the share
///              that got an answer and the median duration. The share also reads as a word (Healthy from 95 %, Degraded from 80 %,
///              Failing below) with an icon, so a weak source stands out without colour. The words are a reading aid; the API reports
///              only the numbers.
/// </summary>
public sealed partial class SourceHealthPage : AdminPageBase
{
	#region Constants
	/// <summary>
	/// The success rate from which a source reads as healthy.
	/// </summary>
	private const double HealthyRate = 0.95;

	/// <summary>
	/// The success rate from which a source reads as degraded.
	/// </summary>
	private const double DegradedRate = 0.80;
	#endregion

	#region Static Instances
	/// <summary>
	/// The periods offered, in days.
	/// </summary>
	private static readonly int[] Periods = [7, 30, 90];
	#endregion

	#region Fields
	/// <summary>
	/// The period shown, in days.
	/// </summary>
	private int days = 30;

	/// <summary>
	/// The report last read, or <see langword="null"/> before the first read or after a failure.
	/// </summary>
	private SourceHealthReportResponse? report;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ReloadAsync();
	#endregion

	#region Event Handlers
	/// <summary>
	/// Reads the report for another period.
	/// </summary>
	/// <param name="selected">The period chosen, in days.</param>
	/// <returns>A task that completes when the report is up to date.</returns>
	private Task OnDaysChangedAsync(int selected)
	{
		days = selected;
		return ReloadAsync();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the report of the chosen period.
	/// </summary>
	/// <returns>A task that completes when the report is up to date.</returns>
	private async Task ReloadAsync()
	{
		report = await LoadAsync(token => Api.GetSourceHealthAsync(days, token)).ConfigureAwait(true);
	}

	/// <summary>
	/// Reads a source's success rate as a word.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>Healthy, Degraded or Failing.</returns>
	private static string HealthOf(SourceHealthResponse source)
	{
		if (source.SuccessRate >= HealthyRate)
		{
			return "Healthy";
		}

		return source.SuccessRate >= DegradedRate ? "Degraded" : "Failing";
	}

	/// <summary>
	/// Formats a success rate as a percentage.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The percentage, with one decimal.</returns>
	private static string RateOf(SourceHealthResponse source) => (source.SuccessRate * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";
	#endregion
}
