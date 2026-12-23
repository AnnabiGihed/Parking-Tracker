using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Shared.Features.SpotCheck.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Navigation;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using ParkingTracker.ViewModels.Features.SpotCheck.Status;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Shared.Tests.Features.SpotCheck.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Component tests for <see cref="StatusBlock"/> (the verdict banner), <see cref="SpotActions"/>, <see cref="LiveChips"/> and
///              <see cref="NearestSpot"/>, built from Radzen: the banner keeps the <c>.hero-title</c> and <c>.hero-sub</c> classes the emulator
///              test reads, takes the tone of every verdict, escapes the decision text and offers "Try again" offline; the sheet offers
///              <c>#parkedHere</c> and the other actions of the verdict, and the nearest spot opens the Waze link through the launcher.
/// </summary>
public sealed class StatusBlockTests : UiTestContext
{
	#region Status Block Tests
	/// <summary>
	/// Verifies the invitation shown before any check: unknown tone, "Find a spot", the live region and the hint.
	/// </summary>
	[Fact]
	public void Render_BeforeAnyCheck_ShouldShowTheInvitationInTheHeroClasses()
	{
		var cut = Render<StatusBlock>();

		cut.Find(".hero-title").TextContent.Should().Be("Find a spot");
		cut.Find(".hero-sub").TextContent.Should().Contain("my location");
		cut.Find("#status").ClassList.Should().Contain(["banner", "unknown", "idle"]);
		cut.Find("#status").GetAttribute("role").Should().Be("status");
		cut.Find("#status").GetAttribute("aria-live").Should().Be("polite");
	}

	/// <summary>
	/// Verifies that an answer fills the title, the "why", the "until" and the freshness lines and takes the tone of the verdict.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_PaidAnswer_ShouldFillTheBannerAndTakeItsTone()
	{
		AnswerChecks(InZone(Verdict.Pay));
		AnswerSearches();
		var cut = Render<StatusBlock>();

		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));

		cut.Find(".hero-title").TextContent.Should().Be("Pay here");
		cut.Find(".hero-sub").TextContent.Should().Be("The street list of your sector is not available.");
		cut.Find(".hero-fresh").TextContent.Should().Be("Live · 10:00");
		cut.Find("#status").ClassList.Should().Contain("pay");
		cut.FindAll(".hero-until").Should().BeEmpty("the zone of the test carries no rule, so there are no paid hours to show");
	}

	/// <summary>
	/// Verifies that the decision text is shown as text, not as markup.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_DetailWithMarkup_ShouldEscapeIt()
	{
		AnswerChecks(SpotDecision.Create(Verdict.CantVerify, DecisionReason.Of(ReasonCode.SavedDataUnreadable, ReasonArgument.Raw("<img src=x onerror=alert(1)>"))));
		var cut = Render<StatusBlock>();

		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));

		cut.Find(".hero-sub").InnerHtml.Should().Contain("&lt;img src=x onerror=alert(1)&gt;");
		cut.FindAll(".hero-sub img").Should().BeEmpty();
		cut.Find(".hero-until").TextContent.Should().Be("Read the street signs to be sure");
	}

	/// <summary>
	/// Verifies that the banner takes the tone class of every verdict, with the title and the "why" line, on the elements the emulator test reads.
	/// </summary>
	/// <param name="verdict">The verdict answered.</param>
	/// <param name="tone">The tone class expected on the banner.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(Verdict.Free, "free")]
	[InlineData(Verdict.FreeNow, "free")]
	[InlineData(Verdict.TimeLimited, "free")]
	[InlineData(Verdict.Pay, "pay")]
	[InlineData(Verdict.Reserved, "pay")]
	[InlineData(Verdict.ParkingDisc, "check")]
	[InlineData(Verdict.CheckNumber, "check")]
	[InlineData(Verdict.CheckCard, "check")]
	[InlineData(Verdict.CheckSigns, "check")]
	[InlineData(Verdict.CantVerify, "unknown")]
	public async Task Render_Verdict_ShouldShowItsTitleWhyLineAndToneClass(Verdict verdict, string tone)
	{
		AnswerChecks(SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		AnswerSearches();
		var cut = Render<StatusBlock>();

		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));

		cut.Find(".hero-title").TextContent.Should().Be(SpotStatusPresenter.Present(SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable))).Title);
		cut.Find(".hero-sub").TextContent.Should().Be("The street list of your sector is not available.");
		cut.Find("#status").ClassList.Should().Contain(tone);
		cut.FindAll("#status .hero-icon svg.ic").Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that while a check runs the banner shows the unknown tone, a spinner and "Checking this spot".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_WhileChecking_ShouldShowTheSpinnerAndTheCheckingTitle()
	{
		var release = new TaskCompletionSource<Result<SpotDecision>>();
		Sender.Send(Arg.Any<ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot.DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(_ => release.Task);
		var cut = Render<StatusBlock>();

		var check = cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));

		await cut.WaitForAssertionAsync(() => cut.Find(".hero-title").TextContent.Should().Be("Checking this spot"));
		cut.Find("#status").ClassList.Should().Contain(["unknown", "checking"]);
		cut.FindAll("#status .spinner").Should().HaveCount(1);
		release.SetResult(Result.Success(InZone(Verdict.Free)));
		await check;
		cut.Find(".hero-title").TextContent.Should().Be("Free with your card");
	}

	/// <summary>
	/// Verifies the offline state: unknown tone, "Can't check right now", the honest sentence and "Try again", which checks the place again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Offline_ShouldShowCantCheckAndTryAgainThatChecksAgain()
	{
		AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));
		AnswerSearches();
		var cut = Render<StatusBlock>();
		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));

		cut.Find(".hero-title").TextContent.Should().Be("Can't check right now");
		cut.Find(".hero-sub").TextContent.Should().Be("No connection. The app never guesses free.");
		cut.Find("#status").ClassList.Should().Contain("unknown");
		AnswerChecks(InZone(Verdict.Free));
		await cut.Find("#retryCheck").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.Find(".hero-title").TextContent.Should().Be("Free with your card"));
		cut.FindAll("#retryCheck").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failure that is not about the network offers no "Try again".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_OtherFailure_ShouldNotOfferTryAgain()
	{
		AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SourceUnreachable)));
		var cut = Render<StatusBlock>();

		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));

		cut.FindAll("#retryCheck").Should().BeEmpty();
	}
	#endregion

	#region Details Button Tests
	/// <summary>
	/// Verifies that the chevron button and a tap on the banner open the details only while the banner holds an answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DetailsButton_WithAnAnswer_ShouldOpenTheDetailsAndHideWithoutOne()
	{
		var cut = Render<StatusBlock>();
		cut.FindAll("#detailsBtn").Should().BeEmpty();
		AnswerChecks(InZone(Verdict.Free));
		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));
		var details = Resolve<SpotDetailsViewModel>();

		await cut.Find("#detailsBtn").ClickAsync();
		details.IsOpen.Should().BeTrue();
		details.Close();
		await cut.Find(".banner-row").ClickAsync();

		cut.Find("#detailsBtn").GetAttribute("aria-label").Should().Be("Spot details");
		details.IsOpen.Should().BeTrue();
	}
	#endregion

	#region Spot Actions Tests
	/// <summary>
	/// Verifies that a free spot offers "I parked here" as <c>#parkedHere</c>, which saves the car and shows the Car tab.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_FreeSpot_ShouldOfferParkedHere()
	{
		AnswerChecks(InZone(Verdict.Free));
		var cut = Render<SpotActions>();
		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));

		await cut.Find("#parkedHere").ClickAsync();

		_ = Settings.Received(1).SaveCarAsync(Arg.Any<ParkingTracker.Domain.Features.Cars.ValueObjects.ParkedCar>());
		Resolve<ParkingTracker.ViewModels.Features.Shell.ShellViewModel>().Current.Should().Be(ParkingTracker.ViewModels.Features.Shell.AppTab.Car);
	}

	/// <summary>
	/// Verifies that "I parked here" offers the choice of the space on the Here tab when spaces are near the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkedHere_SpacesNear_ShouldOfferTheSpaceOnTheHereTab()
	{
		AnswerChecks(InZone(Verdict.Free));
		var cut = Render<SpotActions>();
		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, "Free here", string.Empty));
		AnswerSpaces(Here);
		Resolve<ShellViewModel>().Select(AppTab.Car);

		await cut.Find("#parkedHere").ClickAsync();

		await cut.WaitForAssertionAsync(() => Resolve<ShellViewModel>().Current.Should().Be(AppTab.Here));
		Resolve<SpaceChoiceViewModel>().IsActive.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the sheet offers no action before any check.
	/// </summary>
	[Fact]
	public void Render_BeforeAnyCheck_ShouldOfferNoActions()
	{
		var cut = Render<SpotActions>();

		cut.FindAll(".actions, .tariff, .notes, #parkedHere").Should().BeEmpty();
	}
	#endregion

	#region Chip Tests
	/// <summary>
	/// Verifies the chips: live time, position, and the coloured zone dot.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_LiveAnswer_ShouldShowTheChips()
	{
		AnswerChecks(InZone(Verdict.Pay));
		AnswerSearches();
		var cut = Render<LiveChips>();

		await cut.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here));

		cut.FindAll(".chip").Select(chip => chip.TextContent.Trim()).Should().Equal("Live · 10:00:00", "Pin", "red zone · Ixelles");
		cut.Find(".chip.live").Should().NotBeNull();
		cut.Find(".zone-chip i").GetAttribute("style").Should().Contain("#7f1d1d");
	}

	/// <summary>
	/// Verifies that the chips show nothing before any check.
	/// </summary>
	[Fact]
	public void Render_BeforeAnyCheck_ShouldShowNoChips()
	{
		var cut = Render<LiveChips>();

		cut.Find("#liveLine").Should().NotBeNull();
		cut.FindAll(".chip").Should().BeEmpty();
	}
	#endregion

	#region Nearest Spot Tests
	/// <summary>
	/// Verifies that the nearest spot shows its title and subtitle and that "Go there" opens the spot in Waze, the default choice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SpotFound_GoThereShouldOpenWazeByDefault()
	{
		AnswerSearches(new FreeSpot(new ParkingTracker.Domain.Features.Shared.ValueObjects.Geo.GeoPoint(50.8252, 4.3608), 25, "Rue Test", "Ixelles", "Rue Test, Ixelles"));
		var cut = Render<NearestSpot>();

		await cut.InvokeAsync(() => Resolve<NearestSpotViewModel>().ShowAsync(Here));

		cut.Find(".spot-title").TextContent.Should().Be("Rue Test, Ixelles");
		cut.Find(".spot-sub").TextContent.Should().Be("Free with your card · 25 m · about 1 min on foot");
		await cut.Find("#goThere").ClickAsync();
		await Launcher.Received(1).OpenAsync(new Uri("https://waze.com/ul?ll=50.825200,4.360800&navigate=yes"), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the text button opens the other application, Google Maps, and that other spots are listed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SeveralSpots_ShouldOpenGoogleMapsAndListTheOthers()
	{
		AnswerSearches(
			new FreeSpot(new ParkingTracker.Domain.Features.Shared.ValueObjects.Geo.GeoPoint(50.8252, 4.3608), 25, "Rue Test", "Ixelles", "Rue Test, Ixelles"),
			new FreeSpot(new ParkingTracker.Domain.Features.Shared.ValueObjects.Geo.GeoPoint(50.8260, 4.3610), 90, "Rue Autre", "Ixelles", "Rue Autre, Ixelles"));
		var cut = Render<NearestSpot>();

		await cut.InvokeAsync(() => Resolve<NearestSpotViewModel>().ShowAsync(Here));
		await cut.Find("#goThereOther").ClickAsync();

		cut.Find(".spot-more").TextContent.Should().Contain("Rue Autre, Ixelles");
		await Launcher.Received(1).OpenAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that with Google Maps chosen in Account, "Go there" opens Google Maps and the text button offers Waze.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_GoogleMapsChosen_GoThereShouldOpenGoogleMapsAndOfferWaze()
	{
		AnswerSearches(new FreeSpot(new ParkingTracker.Domain.Features.Shared.ValueObjects.Geo.GeoPoint(50.8252, 4.3608), 25, "Rue Test", "Ixelles", "Rue Test, Ixelles"));
		var cut = Render<NearestSpot>();
		await cut.InvokeAsync(() => Resolve<NavigationAppViewModel>().SetAsync(NavigationApp.GoogleMaps));
		await cut.InvokeAsync(() => Resolve<NearestSpotViewModel>().ShowAsync(Here));

		cut.Find("#goThereOther").TextContent.Should().Be("Waze");
		await cut.Find("#goThere").ClickAsync();

		await Launcher.Received(1).OpenAsync(new Uri("https://www.google.com/maps/dir/?api=1&destination=50.825200,4.360800&travelmode=driving"), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies the message when no spot is covered.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_NoSpotFound_ShouldSayNoSpotIsCovered()
	{
		AnswerSearches();
		var cut = Render<NearestSpot>();

		await cut.InvokeAsync(() => Resolve<NearestSpotViewModel>().ShowAsync(Here));

		cut.Find("#nearest").ClassList.Should().NotContain("hidden");
		cut.Find(".spot-loading").TextContent.Should().Be("No spot covered by your card within ~400 m right now.");
		cut.FindAll(".nav-row").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies the message when the search fails.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SearchFailed_ShouldShowTheFailureMessage()
	{
		Sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<FreeSpot>>(new Error("Search.Timeout", "offline")));
		var cut = Render<NearestSpot>();

		await cut.InvokeAsync(() => Resolve<NearestSpotViewModel>().ShowAsync(Here));

		cut.Find(".spot-loading").TextContent.Should().Be("Could not search right now (timed out).");
	}

	/// <summary>
	/// Verifies that the block is hidden until a search runs.
	/// </summary>
	[Fact]
	public void Render_NoSearch_ShouldBeHidden()
	{
		var cut = Render<NearestSpot>();

		cut.Find("#nearest").ClassList.Should().Contain("hidden");
	}
	#endregion
}
