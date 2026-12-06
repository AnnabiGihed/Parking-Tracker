using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using Pivot.Framework.Domain.Shared;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Shared.Features.Places.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Tests.Features.Places.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the Places tab: Home and Work rows (setting them starts the picker on Here), the favourites after them,
///              an edit button for each saved place, the verdict chip of each place (spinner, verdict, "Can't check"), and "Add a place" with the reason it is disabled at the limit.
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
		pending.SetResult(Result.Success(InZone(Verdict.Pay)));
		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Pay"));
		cut.FindAll(".verdict-chip .spinner").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed decision shows "Can't check" in the unknown tone, never free.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_DecisionFails_ShouldShowCantCheck()
	{
		Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("Decide.Failed", "boom")));

		var cut = await RenderWithAsync(new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place"));

		await cut.WaitForAssertionAsync(() => cut.Find("#placeHome ~ .verdict-chip").TextContent.Should().Be("Can't check"));
		cut.Find("#placeHome ~ .verdict-chip").ClassList.Should().Contain("tone-unknown").And.NotContain("tone-free");
	}
	#endregion
}
