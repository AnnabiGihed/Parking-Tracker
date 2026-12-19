using System.Globalization;
using Bunit;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.Availability;
using ParkingTracker.AdminWeb.Features.Shell;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.Pages;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests of the spot availability page (ADR-0045 section 3): one row per day with the three region-wide totals and no
///              other figure, a notice for an empty period, the failure of the call shown as an error notice and the texts in French and Dutch.
/// </summary>
public sealed class AvailabilityPageTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The context the components render in.
	/// </summary>
	private readonly PageTestContext context = new();

	/// <summary>
	/// The language of the thread when the test started, put back when it ends so no other test reads a language this one chose.
	/// </summary>
	private readonly CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that each day is a row with its three totals, for the period of 30 days.
	/// </summary>
	[Fact]
	public void Page_WithTotals_ShouldShowOneRowPerDay()
	{
		context.Api.GetAvailabilityTotalsAsync(30, Arg.Any<CancellationToken>()).Returns(Result.Success(new AvailabilityTotalsResponse(30,
		[
			new AvailabilityDailyTotalResponse(new DateOnly(2026, 12, 18), 42, 31, 6),
			new AvailabilityDailyTotalResponse(new DateOnly(2026, 12, 17), 10, 7, 0),
		])));

		var page = context.Render<AvailabilityPage>();

		var rows = page.FindAll("#totalsTable tbody tr").Select(row => row.TextContent).ToList();
		rows.Should().HaveCount(2);
		rows[0].Should().Contain("2026-12-18").And.Contain("42").And.Contain("31").And.Contain("6");
		rows[1].Should().Contain("2026-12-17");
	}

	/// <summary>
	/// Verifies that a period without totals says so.
	/// </summary>
	[Fact]
	public void Page_WithoutTotals_ShouldSaySo()
	{
		context.Api.GetAvailabilityTotalsAsync(30, Arg.Any<CancellationToken>()).Returns(Result.Success(new AvailabilityTotalsResponse(30, [])));

		context.Render<AvailabilityPage>().Markup.Should().Contain("No totals for this period.");
	}

	/// <summary>
	/// Verifies that a failure of the call is shown as an error notice with the text of the error.
	/// </summary>
	[Fact]
	public void Page_AfterAFailure_ShouldShowTheErrorNotice()
	{
		context.Api.GetAvailabilityTotalsAsync(30, Arg.Any<CancellationToken>()).Returns(Result.Failure<AvailabilityTotalsResponse>(new Error("AdminApi.Unavailable", "The service is down.")));

		context.Render<AvailabilityPage>().Find(".error-notice").TextContent.Should().Contain("The service is down.");
	}

	/// <summary>
	/// Verifies that the title and the empty notice are written in the language.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="title">The expected title.</param>
	/// <param name="empty">The expected notice.</param>
	[Theory]
	[InlineData("fr", "Disponibilité des places", "Aucun total pour cette période.")]
	[InlineData("nl", "Beschikbaarheid van plaatsen", "Geen totalen voor deze periode.")]
	public void Page_InFrenchOrDutch_ShouldBeWrittenInTheLanguage(string language, string title, string empty)
	{
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
		context.Api.GetAvailabilityTotalsAsync(30, Arg.Any<CancellationToken>()).Returns(Result.Success(new AvailabilityTotalsResponse(30, [])));

		var page = context.Render<AvailabilityPage>();

		page.Find("h1").TextContent.Should().Be(title);
		page.Markup.Should().Contain(empty);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		CultureInfo.CurrentUICulture = originalUiCulture;
		context.Dispose();
	}
	#endregion
}
