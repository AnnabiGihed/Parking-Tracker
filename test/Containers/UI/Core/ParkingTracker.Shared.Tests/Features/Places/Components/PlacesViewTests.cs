using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using Pivot.Framework.Domain.Shared;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Shared.Features.Places.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Tests.Features.Places.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the Places tab: Home and Work rows (setting them starts the picker on Here), the favourites after them,
///              an edit button for each saved place, the verdict chip of each place (spinner, verdict, "Retry", the nearest free spot of a place on a building, "No free spot"), and "Add a place" with the reason it is disabled at the limit.
/// </summary>
public sealed class PlacesViewTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// A position in Brussels.
	/// </summary>
	private static readonly GeoPoint Centre = new(50.8503, 4.3517);

	/// <summary>
	/// Renders the tab over the given saved places.
	/// </summary>
	/// <param name="saved">The places the store holds.</param>
	/// <returns>The rendered tab.</returns>
	private async Task<IRenderedComponent<PlacesView>> RenderWithAsync(params PlaceShortcut[] saved)
	{
		Places.GetPlacesAsync(Arg.Any<CancellationToken>()).Returns(saved);
		await Resolve<PlacesViewModel>().LoadAsync().ConfigureAwait(false);
		return Render<PlacesView>();
	}
	#endregion

	#region Rows Tests
	/// <summary>
	/// Verifies that without saved places the rows invite to set home and work, and no edit button is drawn.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_NothingSaved_ShouldInviteToSetHomeAndWork()
	{
		var cut = await RenderWithAsync();

		cut.Find("#placeHome .row-title").TextContent.Should().Be("Set home");
		cut.Find("#placeWork .row-title").TextContent.Should().Be("Set work");
		cut.FindAll("#placeHomeEdit, #placeWorkEdit").Should().BeEmpty();
		cut.Find("h1").TextContent.Should().Be("Your places");
	}

	/// <summary>
	/// Verifies that a saved home shows its address, an edit button, and that the favourites follow Work.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Saved_ShouldListHomeWorkAndFavouritesWithEditButtons()
	{
		var cut = await RenderWithAsync(
			new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"),
			new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Favourite, "Gym", Centre, "Rue Neuve 1"));

		cut.Find("#placeHome .row-title").TextContent.Should().Be("Home");
		cut.Find("#placeHome .row-sub").TextContent.Should().Be("Grand-Place");
		cut.FindAll("#placeHomeEdit").Should().ContainSingle();
		var titles = cut.FindAll("#placesList .row-title").Select(title => title.TextContent);
		titles.Should().Equal("Home", "Set work", "Gym");
		cut.FindAll("button[aria-label='Edit Gym']").Should().ContainSingle();
	}
	#endregion

	#region Action Tests
	/// <summary>
	/// Verifies that an unset row returns to Here and starts the picker.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetHome_Tap_ShouldReturnToHereAndStartThePicker()
	{
		var cut = await RenderWithAsync();
		Resolve<ShellViewModel>().Select(AppTab.Places);

		await cut.Find("#placeHome").ClickAsync();

		Resolve<ShellViewModel>().Current.Should().Be(AppTab.Here);
		Resolve<PlacePickerViewModel>().IsActive.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that "Add a place" returns to Here and starts the picker for a favourite.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Add_Tap_ShouldReturnToHereAndStartThePicker()
	{
		var cut = await RenderWithAsync();
		Resolve<ShellViewModel>().Select(AppTab.Places);

		await cut.Find("#favouriteAdd").ClickAsync();

		Resolve<ShellViewModel>().Current.Should().Be(AppTab.Here);
		Resolve<PlacePickerViewModel>().IsActive.Should().BeTrue();
		cut.FindAll("#favouriteAddReason").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that at the limit "Add a place" is disabled and says why.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Add_AtTheLimit_ShouldBeDisabledWithAReason()
	{
		var full = Enumerable.Range(0, SavedPlaces.MaximumFavourites)
			.Select(index => new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Favourite, "Place " + index, Centre, string.Empty))
			.ToArray();

		var cut = await RenderWithAsync(full);

		cut.Find("#favouriteAdd").HasAttribute("disabled").Should().BeTrue();
		cut.Find("#favouriteAddReason").TextContent.Should().Be(FavouritesViewModel.LimitReachedText);
	}
	#endregion

	#region Verdict Chip Tests
	/// <summary>
	/// Verifies that each saved place gets the chip of its verdict when the tab opens, in the tone of the banner, and that a place that
	/// is not set has none.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Saved_ShouldShowTheVerdictChipOfEachPlace()
	{
		AnswerChecks(InZone(Verdict.Free));

		var cut = await RenderWithAsync(
			new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"),
			new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Favourite, "Gym", Centre, "Rue Neuve 1"));

		await cut.WaitForAssertionAsync(() => cut.FindAll("#placesList .verdict-chip.tone-free").Should().HaveCount(2));
		cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Free");
		cut.FindAll("#placeWork ~ .verdict-chip").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a small spinner chip shows while the answer is read, and the words replace it when the answer comes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_AnswerPending_ShouldShowASpinnerChipThenTheVerdict()
	{
		var pending = new TaskCompletionSource<Result<SpotDecision>>();
		Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(_ => pending.Task);

		var cut = await RenderWithAsync(new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"));

		await cut.WaitForAssertionAsync(() => cut.FindAll("#placeHome ~ .verdict-chip .spinner").Should().ContainSingle());
		pending.SetResult(Result.Success(InZone(Verdict.Free)));
		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Free"));
		cut.FindAll(".verdict-chip .spinner").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed decision shows "Retry" in the unknown tone with the reason under the row, never free.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_DecisionFails_ShouldShowRetryWithTheReason()
	{
		Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("Decide.Failed", "boom")));

		var cut = await RenderWithAsync(new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"));

		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Retry"));
		cut.Find("#placeHome ~ .verdict-chip").ClassList.Should().Contain("tone-unknown").And.NotContain("tone-free");
		cut.Find("#placeHome ~ .verdict-chip").GetAttribute("aria-label").Should().Be("The check did not work. Try again.");
		cut.Find("#placeHome .row-note").TextContent.Should().Be("The check did not work. Try again.");
	}

	/// <summary>
	/// Verifies that a plain chip is text, not a button, and that its row has no note.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_RealAnswer_ShouldDrawATextChipWithoutNote()
	{
		AnswerChecks(InZone(Verdict.Free));

		var cut = await RenderWithAsync(new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"));

		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Free"));
		cut.Find("#placeHome ~ .verdict-chip").TagName.Should().Be("SPAN");
		cut.FindAll(".row-note").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a place saved on a building shows the nearest free spot as a text chip with its street and distance in the note, and
	/// no "Set spot" button.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_OffStreetWithASpot_ShouldShowTheNearbySpotInTheNote()
	{
		AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		AnswerSearches(new FreeSpot(Centre, 119.6, "Rue de la Gare", "ETTERBEEK", "Rue de la Gare"));

		var cut = await RenderWithAsync(new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"));

		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Free · 120 m"));
		cut.Find("#placeHome ~ .verdict-chip").TagName.Should().Be("SPAN");
		cut.Find("#placeHome .row-note").TextContent.Should().Be("Free on Rue de la Gare, 120 m away");
		cut.Find("#placeHome .row-note").ClassList.Should().Contain("tone-free");
		cut.Markup.Should().NotContain("Set spot");
	}

	/// <summary>
	/// Verifies that a place with no free spot within the search area says so in the note, with the pay tone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_OffStreetWithNoSpot_ShouldSayNoFreeSpot()
	{
		AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		AnswerSearches();

		var cut = await RenderWithAsync(new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Favourite, "Gym", Centre, "Rue Neuve 1"));

		await cut.WaitForAssertionAsync(() => cut.Find("#placesList .verdict-chip").TextContent.Should().Be("No free spot"));
		cut.Find("#placesList .verdict-chip").ClassList.Should().Contain("tone-pay");
		cut.Find("#placesList .row-note").TextContent.Should().Be("No free spot for your card within 400 m.");
		cut.Find("#placesList .row-note").ClassList.Should().Contain("tone-pay");
	}

	/// <summary>
	/// Verifies that the "Retry" chip is a button with the reason, and that it does not open the picker.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Chip_Retry_ShouldBeAButtonThatDoesNotOpenThePicker()
	{
		AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));
		var cut = await RenderWithAsync(new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"));
		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Retry"));
		cut.Find("#placeHome .row-note").TextContent.Should().Be("No internet connection. The app only answers with live data.");
		cut.Find("#placeHome ~ button.verdict-chip").GetAttribute("aria-label").Should().Be("No internet connection. The app only answers with live data.");

		await cut.Find("#placeHome ~ .verdict-chip").ClickAsync();

		Resolve<PlacePickerViewModel>().IsActive.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the "Retry" chip of a place that could not be verified decides the place again and shows the new answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Chip_CantVerify_ShouldDecideTheSameAgain()
	{
		AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));
		var cut = await RenderWithAsync(new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"));
		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Retry"));
		AnswerChecks(InZone(Verdict.Free));

		await cut.Find("#placeHome ~ .verdict-chip").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Free"));
		Resolve<PlacePickerViewModel>().IsActive.Should().BeFalse();
		cut.FindAll(".row-note").Should().BeEmpty();
	}
	#endregion
}
