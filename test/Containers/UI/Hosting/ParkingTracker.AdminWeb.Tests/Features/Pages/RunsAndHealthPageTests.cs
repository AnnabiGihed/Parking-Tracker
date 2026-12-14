using Bunit;
using Microsoft.AspNetCore.Components;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Runs;
using ParkingTracker.AdminWeb.Features.Shared;
using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.AdminWeb.Features.SourceHealth;
using ParkingTracker.Contracts.Features.Admin;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.Pages;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests of the run list with its paging, the run detail, the source health page, the status badge and the age text.
/// </summary>
public sealed class RunsAndHealthPageTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The context the components render in.
	/// </summary>
	private readonly PageTestContext context = new();
	#endregion

	#region Runs Tests
	/// <summary>
	/// Verifies that the list shows each run with its status label and a link to its detail, and the page count.
	/// </summary>
	[Fact]
	public void Runs_ShouldListTheRunsWithALinkToTheDetail()
	{
		var run = Run();
		context.Api.GetRunsAsync(Arg.Any<RunFilter>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new RefreshRunsResponse([run], 1, 25, 60)));

		var page = context.Render<RunsPage>();

		var row = page.Find("#runsTable tbody tr");
		row.TextContent.Should().Contain("BE-BRU").And.Contain("Failed").And.Contain("Timeout");
		row.QuerySelector("a")!.GetAttribute("href").Should().Be($"runs/{run.Id}");
		page.Find("#runsPage").TextContent.Should().Contain("Page 1 of 3").And.Contain("60 runs");
		page.Find("#runsPrevious").HasAttribute("disabled").Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the next button asks the API for page 2 and the search button starts again at page 1 with the area typed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Runs_NextAndSearch_ShouldCallTheApiWithThePage()
	{
		context.Api.GetRunsAsync(Arg.Any<RunFilter>(), Arg.Any<CancellationToken>()).Returns(call => Result.Success(new RefreshRunsResponse([Run()], call.Arg<RunFilter>().Page, 25, 60)));
		var page = context.Render<RunsPage>();

		await page.Find("#runsNext").ClickAsync(new());

		await context.Api.Received(1).GetRunsAsync(Arg.Is<RunFilter>(filter => filter.Page == 2), Arg.Any<CancellationToken>());
		page.Find("#runsPage").TextContent.Should().Contain("Page 2 of 3");

		await page.Find("#runsArea").ChangeAsync(new ChangeEventArgs { Value = "BE-BRU" });
		await page.Find("#runsSearch").ClickAsync(new());

		await context.Api.Received().GetRunsAsync(Arg.Is<RunFilter>(filter => filter.Page == 1 && filter.Area == "BE-BRU"), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failing API shows a notice.
	/// </summary>
	[Fact]
	public void Runs_ApiFailure_ShouldShowANotice()
	{
		context.Api.GetRunsAsync(Arg.Any<RunFilter>(), Arg.Any<CancellationToken>()).Returns(AdminApiErrors.Failure<RefreshRunsResponse>(AdminApiErrors.Unavailable()));

		var page = context.Render<RunsPage>();

		page.Find(".error-notice").TextContent.Should().Contain("not answering");
		page.FindAll("#runsTable").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the detail shows the run and the failure of each source fetch.
	/// </summary>
	[Fact]
	public void RunDetail_ShouldShowTheRunAndItsFetches()
	{
		var run = Run();
		context.Api.GetRunAsync(run.Id, Arg.Any<CancellationToken>()).Returns(Result.Success(new RefreshRunDetailResponse(run, [new SourceFetchResponse("Parking", "Failed", 3, 0, 120, 450, "Timeout", "No answer in 30 s", null)])));

		var page = context.Render<RunDetailPage>(parameters => parameters.Add(p => p.Id, run.Id));

		page.Find("#runSummary").TextContent.Should().Contain("BE-BRU").And.Contain("Daily").And.Contain("2026-12-05");
		page.Find("#fetchesTable tbody").TextContent.Should().Contain("Parking").And.Contain("Timeout").And.NotContain("No answer in 30 s").And.Contain("450");
	}

	/// <summary>
	/// Verifies that a run the API does not know shows a notice.
	/// </summary>
	[Fact]
	public void RunDetail_NotFound_ShouldShowANotice()
	{
		context.Api.GetRunAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(AdminApiErrors.Failure<RefreshRunDetailResponse>(AdminApiErrors.NotFound()));

		var page = context.Render<RunDetailPage>(parameters => parameters.Add(p => p.Id, Guid.NewGuid()));

		page.Find(".error-notice").TextContent.Should().Contain("does not know");
	}
	#endregion

	#region Source Health Tests
	/// <summary>
	/// Verifies that the health of each source is a label with an icon, from its success rate.
	/// </summary>
	[Fact]
	public void SourceHealth_ShouldLabelEachSourceFromItsSuccessRate()
	{
		context.Api.GetSourceHealthAsync(30, Arg.Any<CancellationToken>()).Returns(Result.Success(new SourceHealthReportResponse(30,
		[
			new SourceHealthResponse("Parking", 100, 0.99, 300),
			new SourceHealthResponse("Zones", 100, 0.85, 900),
			new SourceHealthResponse("Signs", 100, 0.5, 1200),
		])));

		var page = context.Render<SourceHealthPage>();

		page.FindAll("#healthTable .status-label").Select(label => label.TextContent).Should().Equal("Healthy", "Degraded", "Failing");
		page.Find("#healthTable").TextContent.Should().Contain("99 %").And.Contain("900 ms");
	}
	#endregion

	#region Shared Component Tests
	/// <summary>
	/// Verifies that a status always shows its label and an icon, and that an unknown status still shows its label.
	/// </summary>
	/// <param name="status">The status.</param>
	[Theory]
	[InlineData("Failed")]
	[InlineData("Fresh")]
	[InlineData("Something new")]
	public void StatusBadge_ShouldShowTheLabelAndAnIcon(string status)
	{
		var badge = context.Render<StatusBadge>(parameters => parameters.Add(p => p.Status, status));

		badge.Find(".status-label").TextContent.Should().Be(status);
		badge.FindAll(".rzi").Should().ContainSingle();
	}

	/// <summary>
	/// Verifies how an age is worded.
	/// </summary>
	/// <param name="minutes">How long ago, in minutes.</param>
	/// <param name="expected">The wording.</param>
	[Theory]
	[InlineData(0, "just now")]
	[InlineData(5, "5 min ago")]
	[InlineData(180, "3 h ago")]
	[InlineData(3000, "2 d ago")]
	public void AgeText_ShouldWordTheAge(int minutes, string expected)
	{
		var now = new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

		AgeText.Of(now.AddMinutes(-minutes), now).Should().Be(expected);
		AgeText.Of(null, now).Should().Be("never");
		AgeText.Stamp(null).Should().Be("-");
		AgeText.Stamp(now).Should().Be("2026-12-05 12:00 UTC");
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose() => context.Dispose();
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates a failed run of the area BE-BRU.
	/// </summary>
	/// <returns>The run.</returns>
	private static RefreshRunResponse Run()
	{
		return new RefreshRunResponse(Guid.NewGuid(), "BE-BRU", "Daily", "Scheduled", 1, new DateOnly(2026, 12, 5), "Failed", new DateTimeOffset(2026, 12, 5, 3, 0, 0, TimeSpan.Zero), null, "Timeout");
	}
	#endregion
}
