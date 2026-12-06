using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Datasets;
using ParkingTracker.AdminWeb.Features.Schedules;
using ParkingTracker.Contracts.Features.Admin;
using Pivot.Framework.Domain.Shared;
using Radzen;

namespace ParkingTracker.AdminWeb.Tests.Features.Pages;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests of the schedule editor (the API's validation error on the row, a new request identifier for every run now)
///              and of the datasets page (approve and delete only after the confirm dialog, and only for rejected snapshots).
/// </summary>
public sealed class SchedulesAndDatasetsPageTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The context the components render in.
	/// </summary>
	private readonly PageTestContext context = new();
	#endregion

	#region Schedule Tests
	/// <summary>
	/// Verifies that saving a schedule sends the edited cron and the switch, and that the API's validation error appears on that row.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Schedules_SaveRefused_ShouldShowTheApiErrorOnTheRow()
	{
		ProgramAreas();
		context.Api.ChangeScheduleAsync("BE-BRU", "Daily", Arg.Any<ChangeScheduleRequest>(), Arg.Any<CancellationToken>())
			.Returns(AdminApiErrors.Failure(AdminApiErrors.Validation("Run it at most once a day.")));
		var page = context.Render<SchedulesPage>();
		var row = page.Find("tr[data-job='Daily']");

		await row.QuerySelector(".cron-input")!.ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "* * * * *" });
		await row.QuerySelector(".save-schedule")!.ClickAsync(new());

		await context.Api.Received(1).ChangeScheduleAsync("BE-BRU", "Daily", Arg.Is<ChangeScheduleRequest>(request => request.Cron == "* * * * *" && request.Enabled), Arg.Any<CancellationToken>());
		page.Find("tr[data-job='Daily'] .row-error").TextContent.Should().Contain("Run it at most once a day.");
		page.FindAll("tr[data-job='Weekly'] .row-error").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a saved schedule shows a notice on its row.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Schedules_Saved_ShouldShowANotice()
	{
		ProgramAreas();
		context.Api.ChangeScheduleAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<ChangeScheduleRequest>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		var page = context.Render<SchedulesPage>();

		await page.Find("tr[data-job='Daily'] .save-schedule").ClickAsync(new());

		page.Find("tr[data-job='Daily'] .row-notice").TextContent.Should().Contain("Saved.");
	}

	/// <summary>
	/// Verifies that every click on run now sends a request identifier of its own, so one click is one run and two clicks are two.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Schedules_RunNow_ShouldSendANewRequestIdentifierPerClick()
	{
		ProgramAreas();
		var sent = new List<RequestRefreshRequest>();
		context.Api.RequestRefreshAsync("BE-BRU", Arg.Do<RequestRefreshRequest>(sent.Add), Arg.Any<CancellationToken>()).Returns(Result.Success());
		var page = context.Render<SchedulesPage>();

		await page.Find("tr[data-job='Daily'] .run-now").ClickAsync(new());
		await page.Find("tr[data-job='Daily'] .run-now").ClickAsync(new());

		sent.Should().HaveCount(2);
		sent.Select(request => request.RequestId).Distinct().Should().HaveCount(2);
		sent.Should().OnlyContain(request => request.RequestId != Guid.Empty && request.Job == "Daily");
		page.Find("tr[data-job='Daily'] .row-notice").TextContent.Should().Contain("Run requested");
	}

	/// <summary>
	/// Verifies that a failing API shows a notice instead of the table.
	/// </summary>
	[Fact]
	public void Schedules_ApiFailure_ShouldShowANotice()
	{
		context.Api.GetAreasAsync(Arg.Any<CancellationToken>()).Returns(AdminApiErrors.Failure<AdminAreasResponse>(AdminApiErrors.Unavailable()));

		var page = context.Render<SchedulesPage>();

		page.Find(".error-notice").TextContent.Should().Contain("not answering");
		page.FindAll("#schedulesTable").Should().BeEmpty();
	}
	#endregion

	#region Dataset Tests
	/// <summary>
	/// Verifies that the page loads the rejected snapshots by default and offers the actions for them only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Datasets_ShouldAskForRejectedSnapshotsAndOfferActionsOnlyForThem()
	{
		ProgramSnapshots(Snapshot("Rejected"), Snapshot("Published"));

		var page = context.Render<DatasetsPage>();

		await context.Api.Received(1).GetDatasetsAsync(Arg.Is<DatasetFilter>(filter => filter.Status == "Rejected"), Arg.Any<CancellationToken>());
		page.FindAll("tbody tr").Should().HaveCount(2);
		page.FindAll(".approve-dataset").Should().ContainSingle();
		page.FindAll(".discard-dataset").Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that nothing happens when the confirm dialog is cancelled, and that approving after a yes calls the API and reports it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Datasets_Approve_ShouldAskFirstAndCallTheApiOnlyAfterYes()
	{
		var snapshot = Snapshot("Rejected");
		ProgramSnapshots(snapshot);
		context.Api.ApproveDatasetAsync(snapshot.Id, Arg.Any<CancellationToken>()).Returns(Result.Success());
		var dialogs = context.Services.GetRequiredService<DialogService>();
		var page = context.Render<DatasetsPage>();

		await AnswerNextDialogAsync(dialogs, page.Find(".approve-dataset"), answer: false);
		await context.Api.DidNotReceive().ApproveDatasetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());

		await AnswerNextDialogAsync(dialogs, page.Find(".approve-dataset"), answer: true);

		await context.Api.Received(1).ApproveDatasetAsync(snapshot.Id, Arg.Any<CancellationToken>());
		await page.WaitForAssertionAsync(() => page.Find("#datasetsNotice").TextContent.Should().Contain("Approved."));
	}

	/// <summary>
	/// Verifies that deleting after a yes calls the API, and that an API refusal is shown as a notice, not thrown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Datasets_DeleteRefused_ShouldShowANotice()
	{
		var snapshot = Snapshot("Rejected");
		ProgramSnapshots(snapshot);
		context.Api.DiscardDatasetAsync(snapshot.Id, Arg.Any<CancellationToken>()).Returns(AdminApiErrors.Failure(AdminApiErrors.Conflict()));
		var dialogs = context.Services.GetRequiredService<DialogService>();
		var page = context.Render<DatasetsPage>();

		await AnswerNextDialogAsync(dialogs, page.Find(".discard-dataset"), answer: true);

		await context.Api.Received(1).DiscardDatasetAsync(snapshot.Id, Arg.Any<CancellationToken>());
		await page.WaitForAssertionAsync(() => page.Find(".error-notice").TextContent.Should().Contain("data changed"));
		page.FindAll("#datasetsNotice").Should().BeEmpty();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose() => context.Dispose();
	#endregion

	#region Private Helpers
	/// <summary>
	/// Clicks a button that opens the confirm dialog and closes the dialog with the answer.
	/// </summary>
	/// <param name="dialogs">The dialog service of the page.</param>
	/// <param name="button">The button to click.</param>
	/// <param name="answer">Whether the visitor confirms.</param>
	/// <returns>A task that completes when the click has been handled.</returns>
	private static async Task AnswerNextDialogAsync(DialogService dialogs, AngleSharp.Dom.IElement button, bool answer)
	{
		var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnOpen(string? title, Type type, Dictionary<string, object?> parameters, DialogOptions options) => opened.TrySetResult();
		dialogs.OnOpen += OnOpen;
		try
		{
			var click = button.ClickAsync(new());
			await opened.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
			dialogs.Close(answer);
			await click.ConfigureAwait(false);
		}
		finally
		{
			dialogs.OnOpen -= OnOpen;
		}
	}

	/// <summary>
	/// Programs the API with one area that has a daily and a weekly job.
	/// </summary>
	private void ProgramAreas()
	{
		context.Api.GetAreasAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAreasResponse(
		[
			new AdminAreaResponse("BE-BRU", "Municipality", [new AdminScheduleResponse("Daily", "0 3 * * *", true), new AdminScheduleResponse("Weekly", "0 4 * * 1", false)], []),
		])));
	}

	/// <summary>
	/// Programs the API with the snapshots.
	/// </summary>
	/// <param name="snapshots">The snapshots to return.</param>
	private void ProgramSnapshots(params DatasetSnapshotResponse[] snapshots)
	{
		context.Api.GetDatasetsAsync(Arg.Any<DatasetFilter>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new DatasetSnapshotsResponse(snapshots)));
	}

	/// <summary>
	/// Creates a snapshot with the status.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <returns>The snapshot.</returns>
	private DatasetSnapshotResponse Snapshot(string status)
	{
		return new DatasetSnapshotResponse(Guid.NewGuid(), "BE-BRU", "Parking", status, 1200, context.Clock.GetUtcNow(), string.Equals(status, "Rejected", StringComparison.Ordinal) ? "RowDrop" : null);
	}
	#endregion
}
