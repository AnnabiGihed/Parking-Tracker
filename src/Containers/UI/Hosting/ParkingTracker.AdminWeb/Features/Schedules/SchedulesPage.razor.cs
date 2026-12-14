using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.AdminWeb.Resources;
using ParkingTracker.Contracts.Features.Admin;
using Pivot.Framework.Domain.Shared;
using Radzen;
using Radzen.Blazor;

namespace ParkingTracker.AdminWeb.Features.Schedules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The schedules page: every refresh job of every area with its cron expression and enabled flag, which Save sends to the
///              API (the sentence of the API's cron rule is shown next to the row when it refuses the expression), and a Run now button
///              that asks for one run of the job. Each click of Run now sends a new request identifier, because the API runs a request
///              identifier once: a repeat of the same one is a retry, a new click is a new run.
/// </summary>
public sealed partial class SchedulesPage : AdminPageBase
{
	#region Fields
	/// <summary>
	/// The rows, or <see langword="null"/> before the first read or after a failure.
	/// </summary>
	private List<ScheduleRow>? rows;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override async Task OnInitializedAsync()
	{
		var areas = await LoadAsync(Api.GetAreasAsync).ConfigureAwait(true);
		rows = areas?.Areas.SelectMany(area => area.Schedules.Select(schedule => new ScheduleRow(area.AreaCode, schedule.Job, schedule.Cron, schedule.Enabled))).ToList();
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Marks the grid row of a schedule with its area and job, so that each row is told apart.
	/// </summary>
	/// <param name="args">The row that is rendered.</param>
	private static void OnRowRender(RowRenderEventArgs<ScheduleRow> args)
	{
		if (args.Data is null)
		{
			return;
		}

		args.Attributes["data-area"] = args.Data.AreaCode;
		args.Attributes["data-job"] = args.Data.Job;
	}

	/// <summary>
	/// Sends the cron expression and the enabled flag of a row to the API.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <returns>A task that completes when the API answered.</returns>
	private async Task SaveAsync(ScheduleRow row)
	{
		await ExecuteAsync(row, SchedulesTexts.Saved, token => Api.ChangeScheduleAsync(row.AreaCode, row.Job, new ChangeScheduleRequest(row.Cron, row.Enabled), token)).ConfigureAwait(true);
	}

	/// <summary>
	/// Asks the API to run the job of a row now, with a request identifier that is new for this click.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <returns>A task that completes when the API answered.</returns>
	private async Task RunNowAsync(ScheduleRow row)
	{
		var request = new RequestRefreshRequest(Guid.NewGuid(), row.Job);
		await ExecuteAsync(row, SchedulesTexts.RunRequested, token => Api.RequestRefreshAsync(row.AreaCode, request, token)).ConfigureAwait(true);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs a request of a row and keeps its outcome on the row.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <param name="success">The confirmation to show when the API accepted the request.</param>
	/// <param name="call">The request.</param>
	/// <returns>A task that completes when the outcome is on the row.</returns>
	private async Task ExecuteAsync(ScheduleRow row, string success, Func<CancellationToken, Task<Result>> call)
	{
		row.IsBusy = true;
		row.Error = null;
		row.Notice = null;
		try
		{
			var worked = await RunAsync(call).ConfigureAwait(true);
			row.Error = worked ? null : ErrorMessage;
			row.Notice = worked ? success : null;
		}
		finally
		{
			row.IsBusy = false;
			ErrorMessage = null;
		}
	}
	#endregion
}
