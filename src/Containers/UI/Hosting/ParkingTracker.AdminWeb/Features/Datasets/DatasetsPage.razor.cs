using Microsoft.AspNetCore.Components;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Shared;
using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.AdminWeb.Resources;
using ParkingTracker.Contracts.Features.Admin;
using Pivot.Framework.Domain.Shared;
using Radzen;
using Radzen.Blazor;

namespace ParkingTracker.AdminWeb.Features.Datasets;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The datasets page: the dataset snapshots, by default the rejected ones, narrowed by area and status. A rejected snapshot
///              can be approved (its area then publishes it, without asking the publication guard again) or deleted with its rows;
///              both ask for confirmation in a dialog first, because neither can be undone from here. A refusal of the API (a snapshot
///              that is no longer rejected, an unknown one) is shown as a notice and the list is read again.
/// </summary>
public sealed partial class DatasetsPage : AdminPageBase
{
	#region Constants
	/// <summary>
	/// The status of a snapshot that waits for a decision.
	/// </summary>
	private const string RejectedStatus = "Rejected";
	#endregion

	#region Static Instances
	/// <summary>
	/// The statuses of a snapshot, for the filter.
	/// </summary>
	private static readonly string[] Statuses = ["Rejected", "Staged", "Validated", "Published", "Superseded"]; // not-user-text: status codes of the API, shown by StatusBadge in the language of the app
	#endregion

	#region Injected Services
	/// <summary>
	/// Gets or sets the Radzen dialog service.
	/// </summary>
	[Inject]
	private DialogService Dialogs { get; set; } = default!;
	#endregion

	#region Fields
	/// <summary>
	/// The area filter.
	/// </summary>
	private string? area;

	/// <summary>
	/// The status filter; rejected snapshots by default.
	/// </summary>
	private string? status = RejectedStatus;

	/// <summary>
	/// The snapshots last read, or <see langword="null"/> before the first read.
	/// </summary>
	private DatasetSnapshotsResponse? snapshots;

	/// <summary>
	/// The confirmation of the last approval or deletion, or <see langword="null"/>.
	/// </summary>
	private string? notice;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the entries of the status filter, labelled in the language of the app.
	/// </summary>
	private static IReadOnlyList<StatusOption> StatusOptions => StatusOption.For(Statuses);
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ReloadAsync();
	#endregion

	#region Event Handlers
	/// <summary>
	/// Marks the grid row of a snapshot with its identifier.
	/// </summary>
	/// <param name="args">The row that is rendered.</param>
	private static void OnRowRender(RowRenderEventArgs<DatasetSnapshotResponse> args)
	{
		if (args.Data is null)
		{
			return;
		}

		args.Attributes["data-snapshot"] = args.Data.Id.ToString("D");
	}

	/// <summary>
	/// Reads the snapshots with the filters as they are now.
	/// </summary>
	/// <returns>A task that completes when the list is up to date.</returns>
	private async Task ReloadAsync()
	{
		var filter = new DatasetFilter(string.IsNullOrWhiteSpace(area) ? null : area.Trim(), null, string.IsNullOrWhiteSpace(status) ? null : status);
		snapshots = await LoadAsync(token => Api.GetDatasetsAsync(filter, token)).ConfigureAwait(true) ?? snapshots;
	}

	/// <summary>
	/// Approves a snapshot after the admin confirmed it.
	/// </summary>
	/// <param name="snapshot">The snapshot.</param>
	/// <returns>A task that completes when the list is up to date.</returns>
	private async Task ApproveAsync(DatasetSnapshotResponse snapshot)
	{
		var question = ResourceText.Format(DatasetsTexts.ApproveQuestion, snapshot.Source, snapshot.AreaCode, snapshot.RowCount);
		await ConfirmAndRunAsync(DatasetsTexts.ApproveTitle, question, DatasetsTexts.Approve, DatasetsTexts.Approved, token => Api.ApproveDatasetAsync(snapshot.Id, token)).ConfigureAwait(true);
	}

	/// <summary>
	/// Deletes a snapshot after the admin confirmed it.
	/// </summary>
	/// <param name="snapshot">The snapshot.</param>
	/// <returns>A task that completes when the list is up to date.</returns>
	private async Task DiscardAsync(DatasetSnapshotResponse snapshot)
	{
		var question = ResourceText.Format(DatasetsTexts.DeleteQuestion, snapshot.Source, snapshot.AreaCode, snapshot.RowCount);
		await ConfirmAndRunAsync(DatasetsTexts.DeleteTitle, question, DatasetsTexts.Delete, DatasetsTexts.Deleted, token => Api.DiscardDatasetAsync(snapshot.Id, token)).ConfigureAwait(true);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a snapshot waits for a decision.
	/// </summary>
	/// <param name="snapshot">The snapshot.</param>
	/// <returns><see langword="true"/> for a rejected snapshot.</returns>
	private static bool IsRejected(DatasetSnapshotResponse snapshot) => string.Equals(snapshot.Status, RejectedStatus, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Asks for confirmation, runs the call when the admin agrees and reads the list again.
	/// </summary>
	/// <param name="title">The title of the dialog.</param>
	/// <param name="question">The question.</param>
	/// <param name="okText">The text of the confirming button.</param>
	/// <param name="success">The confirmation to show when the API accepted the call.</param>
	/// <param name="call">The call.</param>
	/// <returns>A task that completes when the list is up to date.</returns>
	private async Task ConfirmAndRunAsync(string title, string question, string okText, string success, Func<CancellationToken, Task<Result>> call)
	{
		notice = null;
		var agreed = await Dialogs.Confirm(question, title, new ConfirmOptions { OkButtonText = okText, CancelButtonText = SharedTexts.Cancel }).ConfigureAwait(true);
		if (!agreed.GetValueOrDefault())
		{
			return;
		}

		var worked = await RunAsync(call).ConfigureAwait(true);
		var failure = ErrorMessage;
		await ReloadAsync().ConfigureAwait(true);
		notice = worked ? success : null;
		ErrorMessage ??= failure;
	}
	#endregion
}
