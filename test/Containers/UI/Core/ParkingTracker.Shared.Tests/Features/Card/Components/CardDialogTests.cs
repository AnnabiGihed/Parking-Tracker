using System.Globalization;
using Bunit;
using NSubstitute;
using Radzen.Blazor;
using ParkingTracker.Application.Features.Cards.Queries.ReadCard;
using ParkingTracker.Application.Features.Cards.Services;
using ParkingTracker.Application.Features.Sectors.Queries.GetMailles;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Shared.Features.Card.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.Shared;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Shared.Tests.Features.Card.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Component tests for the card dialog: it saves a typed card through the
///              settings store, shows the areas of a municipality with areas, has the scan button and fills the fields it found, and warns before expiry with a Renew link.
/// </summary>
public sealed class CardDialogTests : UiTestContext
{
	#region Dialog Tests
	/// <summary>
	/// Verifies that the dialog is closed until the view model opens it.
	/// </summary>
	[Fact]
	public void Render_Closed_ShouldDrawNothing()
	{
		var cut = RenderInDialogHost<CardDialog>();

		cut.FindAll("#cardForm").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the typed card is saved through the settings store, with the plate in capitals, and that the dialog closes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_TypedCard_ShouldSaveThroughTheSettingsStore()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		await PickDatesAsync(cut, new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1));
		await cut.Find("#cardPlate").ChangeAsync("1-abc 234");
		await cut.Find("#cardNumber").ChangeAsync("B000-000-001");
		await TickAsync(cut, "#tolBox", 0);
		await cut.Find("#cardForm").SubmitAsync();

		_ = Settings.Received(1).SaveCardAsync(Arg.Is<ParkingCard>(card => string.Equals(card.Municipality, "bruxelles", StringComparison.Ordinal)
			&& string.Equals(card.Sector, "louise", StringComparison.Ordinal)
			&& string.Equals(card.Plate, "1ABC234", StringComparison.Ordinal)
			&& string.Equals(card.Number, "B000-000-001", StringComparison.Ordinal)
			&& card.Tolerances.Count == 1
			&& card.Period == new CardPeriod(new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1))));
		cut.FindAll("#cardForm").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the plate is written in capitals as it is typed and that the field asks the phone keyboard for capitals.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PlateInput_TypedLowerCase_ShouldBeUpperCased()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		await cut.Find("#cardPlate").InputAsync("1abc234");

		Resolve<CardViewModel>().Plate.Should().Be("1ABC234");
		cut.Find("#cardPlate").GetAttribute("autocapitalize").Should().Be("characters");
	}

	/// <summary>
	/// Verifies that a form without dates is not saved and stays open with the reason.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_NoDates_ShouldStayOpenWithTheReason()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		await cut.Find("#cardForm").SubmitAsync();

		cut.Find("[role=alert]").TextContent.Should().Be("Enter the dates the card is valid from and until.");
		_ = Settings.DidNotReceiveWithAnyArgs().SaveCardAsync(default!);
	}

	/// <summary>
	/// Verifies that a municipality with areas loads them into a checklist and that a ticked area is saved with the card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Change_MunicipalityWithAreas_ShouldListTheAreasAndSaveTheTickedOne()
	{
		Sender.Send(Arg.Any<GetMaillesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success(new GetMaillesResponse([new MailleOption("IXLR_1", "Ixelles 1"), new MailleOption("IXLR_2", "Ixelles 2")], [new MailleOption("LIM_X", "Border")])));
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		var municipalities = cut.FindComponent<RadzenDropDown<string>>();
		await cut.InvokeAsync(() => municipalities.Instance.ValueChanged.InvokeAsync("ixelles"));
		await cut.WaitForAssertionAsync(() => cut.FindAll("#maillesBox .rz-chkbox-box").Should().HaveCount(2));
		await TickAsync(cut, "#maillesBox", 1);
		await TickAsync(cut, "#limsBox", 0);
		await PickDatesAsync(cut, new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1));
		await cut.Find("#cardForm").SubmitAsync();

		_ = Settings.Received(1).SaveCardAsync(Arg.Is<ParkingCard>(card => string.Equals(card.Municipality, "ixelles", StringComparison.Ordinal)
			&& card.Sector == null
			&& card.Mailles.Count == 1 && string.Equals(card.Mailles[0], "IXLR_2", StringComparison.Ordinal)
			&& card.Lims.Count == 1 && string.Equals(card.Lims[0], "LIM_X", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the dialog shows the scan button and an empty status line, and keeps its closing note.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Open_ShouldShowTheScanButton()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		cut.Find("#scanBtn").TextContent.Should().Contain("Scan my card");
		cut.Find("#scanStatus").TextContent.Should().BeEmpty();
		cut.Markup.Should().Contain("Stored only on this phone.");
	}

	/// <summary>
	/// Verifies that the scan button fills the fields that were read and shows the line that asks the user to check them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Scan_FieldsRead_ShouldFillTheFormAndAskToCheck()
	{
		Sender.Send(Arg.Any<ReadCardQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success(new ParsedCard("B012-345-678", "1ABC234", null, null, null, null, [])));
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		await cut.Find("#scanBtn").ClickAsync();

		cut.Find("#cardNumber").GetAttribute("value").Should().Be("B012-345-678");
		cut.Find("#cardPlate").GetAttribute("value").Should().Be("1ABC234");
		cut.Find("#scanStatus").TextContent.Should().Be("Filled: number, plate. Please double-check.");
	}
	#endregion

	#region Renewal Tests
	/// <summary>
	/// Verifies that a card that expires within 30 days shows the warning and a Renew link that goes through the launcher.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_CardExpiresSoon_ShouldWarnAndOpenTheRenewalEmail()
	{
		Settings.GetCardAsync().Returns(new ParkingCard("bruxelles", "louise", new CardPeriod(new DateOnly(2026, 1, 1), new DateOnly(2026, 11, 27)), [], [], [], "B000-000-001", "1ABC234"));
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().RefreshLineAsync());
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		cut.Find("#cardWarning").TextContent.Should().Contain("Expires in 10 day(s)");
		await cut.Find("#renewCardLink").ClickAsync();

		await Launcher.Received(1).OpenAsync(new Uri("mailto:circulation.dem@brucity.be?subject=Renouvellement%20carte%20riverain%20B000-000-001"), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a card with plenty of validity left shows neither the warning nor the Renew link.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_CardValidForLong_ShouldNotWarn()
	{
		Settings.GetCardAsync().Returns(new ParkingCard("bruxelles", "louise", new CardPeriod(null, new DateOnly(2027, 1, 1)), [], [], []));
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().RefreshLineAsync());
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		cut.FindAll("#cardWarning").Should().BeEmpty();
		cut.FindAll("#renewCardLink").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that without a card the dialog shows no warning.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_NoCard_ShouldNotWarn()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		cut.FindAll("#cardWarning").Should().BeEmpty();
	}
	#endregion

	#region Radzen Tests
	/// <summary>
	/// Verifies that the dialog is built from Radzen components and shows the fields of a municipality with a sector.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Open_ShouldUseRadzenComponentsAndShowTheSectorFields()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		cut.FindComponents<RadzenDropDown<string>>().Should().HaveCount(2);
		cut.FindComponents<RadzenDatePicker<DateTime?>>().Should().HaveCount(2);
		cut.FindComponents<RadzenTextBox>().Should().HaveCount(2);
		cut.FindComponents<RadzenCheckBoxList<string>>().Should().HaveCount(1);
		cut.Find("#cardForm").Should().NotBeNull();
		cut.Find("#sectorBox").TextContent.Should().Contain("Sector (on your card)");
		cut.Find("#tolBox").TextContent.Should().Contain("Ixelles - Louise");
		cut.Markup.Should().Contain("Bruxelles (Ville) / Brussel (Stad)");
	}

	/// <summary>
	/// Verifies that clearing a date picker empties the date the view model holds.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Change_DateCleared_ShouldEmptyTheDateOfTheViewModel()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());
		await PickDatesAsync(cut, new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1));
		var pickers = cut.FindComponents<RadzenDatePicker<DateTime?>>();

		await cut.InvokeAsync(() => pickers[0].Instance.ValueChanged.InvokeAsync(null));
		await cut.InvokeAsync(() => pickers[1].Instance.ValueChanged.InvokeAsync(null));

		Resolve<CardViewModel>().ValidFrom.Should().BeEmpty();
		Resolve<CardViewModel>().ValidTo.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that unticking a box removes its code from the selection of the view model.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Change_ToleranceUnticked_ShouldRemoveTheCodeFromTheSelection()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());
		await TickAsync(cut, "#tolBox", 0);
		Resolve<CardViewModel>().SelectedTolerances.Should().HaveCount(1);

		await TickAsync(cut, "#tolBox", 0);

		Resolve<CardViewModel>().SelectedTolerances.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a date of the view model that is not a date shows as an empty picker.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_DateNotADate_ShouldShowAnEmptyPicker()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		await cut.InvokeAsync(() => Resolve<CardViewModel>().ValidFrom = "not a date");
		await cut.InvokeAsync(() => Resolve<CardViewModel>().ValidTo = "2027-13-45");
		cut.Render();

		var pickers = cut.FindComponents<RadzenDatePicker<DateTime?>>();
		pickers[0].Instance.Value.Should().BeNull();
		pickers[1].Instance.Value.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a date cleared after it was picked is refused with the visible form error.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_DateCleared_ShouldShowTheFormError()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());
		await PickDatesAsync(cut, new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1));
		var pickers = cut.FindComponents<RadzenDatePicker<DateTime?>>();
		await cut.InvokeAsync(() => pickers[1].Instance.ValueChanged.InvokeAsync(null));

		await cut.Find("#cardForm").SubmitAsync();

		cut.Find("[role=alert]").TextContent.Should().Be("Enter the dates the card is valid from and until.");
		_ = Settings.DidNotReceiveWithAnyArgs().SaveCardAsync(default!);
	}

	/// <summary>
	/// Verifies that a municipality with areas hides the sector and the tolerances, and that one without areas shows only its note.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Change_MunicipalityWithAreas_ShouldHideTheSectorFields()
	{
		Sender.Send(Arg.Any<GetMaillesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success(new GetMaillesResponse([new MailleOption("IXLR_1", "Ixelles 1")], [])));
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		var municipalities = cut.FindComponent<RadzenDropDown<string>>();
		await cut.InvokeAsync(() => municipalities.Instance.ValueChanged.InvokeAsync("ixelles"));

		await cut.WaitForAssertionAsync(() => cut.Find("#sectorBox").TextContent.Should().Contain("Tick every area"));
		cut.Find("#sectorBox").TextContent.Should().NotContain("Sector (on your card)");
		cut.Find("#tolBox").TextContent.Should().BeEmpty();
		cut.FindAll("#limsBox").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the dates in reverse order are refused with the message of the card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_ReversedDates_ShouldStayOpenWithTheReason()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		await PickDatesAsync(cut, new DateOnly(2027, 1, 1), new DateOnly(2026, 1, 1));
		await cut.Find("#cardForm").SubmitAsync();

		cut.Find("[role=alert]").TextContent.Should().NotBeEmpty();
		cut.Find("#cardForm").Should().NotBeNull();
		_ = Settings.DidNotReceiveWithAnyArgs().SaveCardAsync(default!);
	}

	/// <summary>
	/// Verifies that the scan button is disabled and a progress circle shows while a card is being read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Scan_Reading_ShouldDisableTheButtonAndShowProgress()
	{
		var release = new TaskCompletionSource<Result<ParsedCard>>();
		Sender.Send(Arg.Any<ReadCardQuery>(), Arg.Any<CancellationToken>()).Returns(_ => release.Task);
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		var click = cut.Find("#scanBtn").ClickAsync();

		cut.Find("#scanBtn").HasAttribute("disabled").Should().BeTrue();
		cut.FindComponents<RadzenProgressBarCircular>().Should().HaveCount(1);
		release.SetResult(Result.Success(new ParsedCard(null, null, null, null, null, null, [])));
		await click;
		cut.FindComponents<RadzenProgressBarCircular>().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a picked date shows as the short date of the culture, without a time of day, and that the fields open the
	/// calendar instead of taking typed text, so that a tap on a phone brings no keyboard over the dialog.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_DatesPicked_ShouldShowTheShortDateInFieldsWithoutTyping()
	{
		var cut = RenderInDialogHost<CardDialog>();
		await cut.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		await PickDatesAsync(cut, new DateOnly(2026, 11, 1), new DateOnly(2027, 10, 31));

		var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Unspecified).ToString("d", CultureInfo.CurrentCulture);
		var to = new DateTime(2027, 10, 31, 0, 0, 0, DateTimeKind.Unspecified).ToString("d", CultureInfo.CurrentCulture);
		cut.Find("#cardFrom").GetAttribute("value").Should().Be(from);
		cut.Find("#cardTo").GetAttribute("value").Should().Be(to);
		cut.FindComponents<RadzenDatePicker<DateTime?>>().Should().OnlyContain(picker => !picker.Instance.AllowInput);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Picks the two dates through the date pickers of the dialog.
	/// </summary>
	/// <param name="cut">The rendered dialog.</param>
	/// <param name="from">The date the card is valid from.</param>
	/// <param name="to">The date the card is valid until.</param>
	/// <returns>A task that completes when both dates were set.</returns>
	private static async Task PickDatesAsync(IRenderedComponent<RadzenDialog> cut, DateOnly from, DateOnly to)
	{
		var pickers = cut.FindComponents<RadzenDatePicker<DateTime?>>();
		await cut.InvokeAsync(() => pickers[0].Instance.ValueChanged.InvokeAsync(from.ToDateTime(TimeOnly.MinValue))).ConfigureAwait(true);
		await cut.InvokeAsync(() => pickers[1].Instance.ValueChanged.InvokeAsync(to.ToDateTime(TimeOnly.MinValue))).ConfigureAwait(true);
	}

	/// <summary>
	/// Ticks one box of a check-box list of the dialog.
	/// </summary>
	/// <param name="cut">The rendered dialog.</param>
	/// <param name="listSelector">The selector of the element that holds the list.</param>
	/// <param name="index">The position of the box in the list.</param>
	/// <returns>A task that completes when the box was clicked.</returns>
	private static Task TickAsync(IRenderedComponent<RadzenDialog> cut, string listSelector, int index) =>
		cut.FindAll(listSelector + " .rz-chkbox-box")[index].ClickAsync();
	#endregion

	#region Bridge Tests
	/// <summary>
	/// Verifies that the dialog opens as a Radzen bottom sheet with its title and closes when the view model closes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Bridge_OpenAndClose_ShouldShowAndRemoveTheSheet()
	{
		var host = RenderInDialogHost<CardDialog>();
		host.FindAll("#cardForm").Should().BeEmpty();

		await host.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());

		await host.WaitForAssertionAsync(() => host.Find(".rz-dialog-title").TextContent.Should().Be("My parking card"));
		host.FindAll(".rz-dialog.app-sheet #cardForm").Should().HaveCount(1);
		await host.InvokeAsync(Resolve<CardViewModel>().Close);
		await host.WaitForAssertionAsync(() => host.FindAll("#cardForm").Should().BeEmpty());
	}

	/// <summary>
	/// Verifies that the back button of the phone closes the dialog through the bridge.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Bridge_BackButton_ShouldCloseTheDialog()
	{
		var host = RenderInDialogHost<CardDialog>();
		await host.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());
		await host.WaitForAssertionAsync(() => host.FindAll("#cardForm").Should().HaveCount(1));

		var closed = await host.InvokeAsync(Resolve<IBackNavigation>().TryGoBack);

		closed.Should().BeTrue();
		await host.WaitForAssertionAsync(() => host.FindAll("#cardForm").Should().BeEmpty());
		Resolve<CardViewModel>().IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a close by the user (the close button of the sheet) reaches the view model.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Bridge_CloseButton_ShouldCloseTheViewModel()
	{
		var host = RenderInDialogHost<CardDialog>();
		await host.InvokeAsync(() => Resolve<CardViewModel>().OpenAsync());
		await host.WaitForAssertionAsync(() => host.FindAll("#cardForm").Should().HaveCount(1));

		await host.Find(".rz-dialog-titlebar-close").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#cardForm").Should().BeEmpty());
		Resolve<CardViewModel>().IsOpen.Should().BeFalse();
	}
	#endregion
}
