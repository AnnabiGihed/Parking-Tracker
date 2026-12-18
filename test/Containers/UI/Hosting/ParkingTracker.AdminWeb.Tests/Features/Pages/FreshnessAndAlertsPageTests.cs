using Bunit;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Alerts;
using ParkingTracker.AdminWeb.Features.Freshness;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.ParkingData.Freshness;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.Pages;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests of the freshness board, the alerts page and the alerts banner: they show what the API returned, by label
///              and icon, and show a notice instead of throwing when the API fails.
/// </summary>
public sealed class FreshnessAndAlertsPageTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The context the components render in.
	/// </summary>
	private readonly PageTestContext context = new();
	#endregion

	#region Freshness Tests
	/// <summary>
	/// Verifies that the board shows each area with the status label and the age of each source.
	/// </summary>
	[Fact]
	public void Freshness_ShouldShowTheAreasWithStatusAndAge()
	{
		var verified = context.Clock.GetUtcNow().AddMinutes(-5);
		context.Api.GetAreasAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAreasResponse(
		[
			new AdminAreaResponse("BE-BRU", "Municipality", [], [new FreshnessEntryResponse("BE-BRU", "Parking", verified, "Fresh"), new FreshnessEntryResponse("BE-BRU", "Zones", null, "Missing")]),
		])));

		var page = context.Render<FreshnessPage>();

		page.Find("[data-area='BE-BRU']").TextContent.Should().Contain("BE-BRU").And.Contain("5 min ago").And.Contain("never");
		page.FindAll(".status-badge .status-label").Select(label => label.TextContent.Trim()).Should().Contain(["Fresh", "Missing"]);
		page.FindAll(".status-badge .rzi").Should().HaveCount(2);
	}

	/// <summary>
	/// Verifies that an API failure shows a notice with the message and no board.
	/// </summary>
	[Fact]
	public void Freshness_ApiFailure_ShouldShowANotice()
	{
		context.Api.GetAreasAsync(Arg.Any<CancellationToken>()).Returns(AdminApiErrors.Failure<AdminAreasResponse>(AdminApiErrors.Unavailable()));

		var page = context.Render<FreshnessPage>();

		page.Find(".error-notice").TextContent.Should().Contain("The API is not answering");
		page.FindAll("#freshnessBoard").Should().BeEmpty();
	}
	#endregion

	#region Alerts Tests
	/// <summary>
	/// Verifies that the alerts page lists each alert with its kind, area and detail.
	/// </summary>
	[Fact]
	public void AlertsPage_ShouldListTheAlerts()
	{
		context.Api.GetAlertsAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAlertsResponse(
		[
			new AdminAlertResponse("StaleSource", "BE-BRU", "Parking", null, null, "Not verified for 3 days", context.Clock.GetUtcNow().AddHours(-3)),
		])));

		var page = context.Render<AlertsPage>();

		var row = page.Find("#alertsTable tbody tr");
		row.TextContent.Should().Contain("StaleSource").And.Contain("BE-BRU").And.Contain("Parking").And.Contain("Not verified for 3 days").And.Contain("3 h ago");
	}

	/// <summary>
	/// Verifies that the alerts page says so when nothing is open.
	/// </summary>
	[Fact]
	public void AlertsPage_NoAlerts_ShouldSayNoneAreOpen()
	{
		context.Api.GetAlertsAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAlertsResponse([])));

		var page = context.Render<AlertsPage>();

		page.Markup.Should().Contain("No open alerts.");
	}

	/// <summary>
	/// Verifies that the banner counts the open alerts and links to the list.
	/// </summary>
	[Fact]
	public void Banner_OpenAlerts_ShouldShowTheCount()
	{
		context.Api.GetAlertsAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAlertsResponse(
		[
			new AdminAlertResponse("StaleSource", "BE-BRU", "Parking", null, null, "Detail", null),
			new AdminAlertResponse("StaleSource", "BE-BRU", "Parking", null, null, "Detail", null),
		])));

		var banner = context.Render<AlertsBanner>();

		banner.Find(".alerts-banner").TextContent.Should().Contain("2 open alerts");
		banner.Find(".alerts-banner a").GetAttribute("href").Should().Be("alerts");
	}

	/// <summary>
	/// Verifies that the banner is empty without alerts and that a failing API shows a notice rather than hiding the problem.
	/// </summary>
	[Fact]
	public void Banner_NoAlertsOrFailure_ShouldShowNothingOrANotice()
	{
		context.Api.GetAlertsAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAlertsResponse([])));
		context.Render<AlertsBanner>().FindAll(".alerts-banner").Should().BeEmpty();

		context.Api.GetAlertsAsync(Arg.Any<CancellationToken>()).Returns(AdminApiErrors.Failure<AdminAlertsResponse>(AdminApiErrors.Unavailable()));
		context.Render<AlertsBanner>().Find(".alerts-banner").TextContent.Should().Contain("could not be read");
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose() => context.Dispose();
	#endregion
}
