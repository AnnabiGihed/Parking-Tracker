using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Shared;
using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.Contracts.Features.Admin;

namespace ParkingTracker.AdminWeb.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The run list: one page of 50 refresh runs, newest first, narrowed by area, status and a range of start dates, with
///              Previous and Next. Changing a filter and pressing Search goes back to page 1. Each row opens the detail of the run.
///              A failure of the API is shown as a notice and the page it had stays on screen.
/// </summary>
public sealed partial class RunsPage : AdminPageBase
{
	#region Static Instances
	/// <summary>
	/// The status codes of a run, for the filter.
	/// </summary>
	private static readonly string[] Statuses = ["Running", "Succeeded", "Failed", "Abandoned"]; // not-user-text: status codes of the API, the filter sends them as they are
	#endregion

	#region Fields
	/// <summary>
	/// The area filter.
	/// </summary>
	private string? area;

	/// <summary>
	/// The status filter.
	/// </summary>
	private string? status;

	/// <summary>
	/// The earliest start, as a date.
	/// </summary>
	private DateTime? from;

	/// <summary>
	/// The latest start, as a date; the whole day is included.
	/// </summary>
	private DateTime? to;

	/// <summary>
	/// The page last read, or <see langword="null"/> before the first read.
	/// </summary>
	private RefreshRunsResponse? runs;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the entries of the status filter, labelled in the language of the app.
	/// </summary>
	private static IReadOnlyList<StatusOption> StatusOptions => StatusOption.For(Statuses);

	/// <summary>
	/// Gets the number of pages of the last answer, at least 1.
	/// </summary>
	private int PageCount => runs is null || runs.PageSize <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(runs.Total / (double)runs.PageSize));
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => LoadPageAsync(1);
	#endregion

	#region Event Handlers
	/// <summary>
	/// Reads the first page with the filters as they are now.
	/// </summary>
	/// <returns>A task that completes when the list is up to date.</returns>
	private Task SearchAsync() => LoadPageAsync(1);

	/// <summary>
	/// Reads the previous page.
	/// </summary>
	/// <returns>A task that completes when the list is up to date.</returns>
	private Task PreviousAsync() => LoadPageAsync((runs?.Page ?? 1) - 1);

	/// <summary>
	/// Reads the next page.
	/// </summary>
	/// <returns>A task that completes when the list is up to date.</returns>
	private Task NextAsync() => LoadPageAsync((runs?.Page ?? 1) + 1);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads one page of the list and keeps it when the read worked.
	/// </summary>
	/// <param name="page">The page number, from 1.</param>
	/// <returns>A task that completes when the list is up to date.</returns>
	private async Task LoadPageAsync(int page)
	{
		var filter = new RunFilter(
			string.IsNullOrWhiteSpace(area) ? null : area.Trim(),
			string.IsNullOrWhiteSpace(status) ? null : status,
			from is { } start ? new DateTimeOffset(DateTime.SpecifyKind(start.Date, DateTimeKind.Utc)) : null,
			to is { } end ? new DateTimeOffset(DateTime.SpecifyKind(end.Date, DateTimeKind.Utc)).AddDays(1) : null,
			Math.Max(1, page));
		runs = await LoadAsync(token => Api.GetRunsAsync(filter, token)).ConfigureAwait(true) ?? runs;
	}
	#endregion
}
