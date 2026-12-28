using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.AddressSearch.Queries.SearchAddress;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using Radzen.Blazor;
using ParkingTracker.Shared.Features.MapLayers.Components;
using ParkingTracker.Shared.Features.MapLayers.Services;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.Shared.Features.SpotCheck.Pages;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Shared.Tests.Features.SpotCheck.Pages;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Component tests for the <see cref="Home"/> page: once the map exists the page starts following the user, the layers button opens the layers sheet, a pending "Start timer" request opens the timer, a tap on the map drops a pin and shows the answer, the page lays out the banner, the search bar, the controls, the sheet and the tab bar, the map stays mounted under the other tabs and is resized when Here comes back,
///              and disposing it disposes the map module.
/// </summary>
public sealed class HomeTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// Sets up the calls of the map module the page makes.
	/// </summary>
	/// <returns>The module, for verification.</returns>
	private BunitJSModuleInterop SetUpMap()
	{
		var module = JSInterop.SetupModule(MapScript.ModulePath);
		module.SetupVoid("init", _ => true).SetVoidResult();
		module.SetupVoid("observeSheet", _ => true).SetVoidResult();
		module.SetupVoid("setPin", _ => true).SetVoidResult();
		module.SetupVoid("setCandidate", _ => true).SetVoidResult();
		module.SetupVoid("setCar", _ => true).SetVoidResult();
		module.SetupVoid("setSpaceChoice", _ => true).SetVoidResult();
		module.SetupVoid("invalidateSize").SetVoidResult();
		module.SetupVoid("dispose").SetVoidResult();
		return module;
	}
	#endregion

	#region Page Tests
	/// <summary>
	/// Verifies the layout of the page: map, banner, search bar, controls, call to action, sheet and its parts, and the tab bar.
	/// </summary>
	[Fact]
	public void Render_Page_ShouldLayOutTheBannerTheControlsTheSheetAndTheTabBar()
	{
		SetUpMap();

		var cut = Render<Home>();

		cut.Find("#map").Should().NotBeNull();
		cut.Find("#searchInput").GetAttribute("placeholder").Should().Be("Search a street or address");
		cut.FindAll("#cardBtn, #cardLine").Should().BeEmpty();
		cut.Find("#layersBtn").Should().NotBeNull();
		cut.Find("#trackBtn").Should().NotBeNull();
		cut.Find("#findBtn").TextContent.Should().Be("Find free parking");
		cut.FindAll("#sheet #nearest").Should().HaveCount(1);
		cut.FindAll("#sheet #liveLine, #sheet #permBanner, #sheet .tariff, #sheet .notes, #layersPanel").Should().BeEmpty();
		cut.FindAll(".top-stack #status, .top-stack #permBanner, .top-stack #searchForm").Should().HaveCount(3);
		cut.FindAll("#menuBtn, #carBtn, #timerLine, .place-chips").Should().BeEmpty();
		cut.FindAll("#tabBar [role=tab]").Select(tab => tab.Id).Should().Equal("tabHere", "tabCar", "tabPlaces", "tabAccount");
		cut.Find("#carChip").ClassList.Should().Contain("hidden");
		cut.FindAll("#tabLayer").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that when the map is ready the page follows the user.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_MapReady_ShouldFollowTheUser()
	{
		SetUpMap();

		var cut = Render<Home>();

		await cut.WaitForAssertionAsync(() => cut.Find("#trackBtn").ClassList.Should().Contain("active"));
		await Tracker.Received(1).StartAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the layers button opens the layers sheet, which keeps its panel id.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LayersButton_Tap_ShouldOpenTheLayersSheet()
	{
		SetUpMap();
		var host = Render<RadzenDialog>();
		var cut = Render<Home>();

		await cut.Find("#layersBtn").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll(".rz-dialog.app-sheet #layersPanel").Should().HaveCount(1));
	}

	/// <summary>
	/// Verifies that a "Start timer" request of the parking alert, pending at start, opens the Car tab with the timer sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_WithAPendingTimerRequest_ShouldOpenTheCarTabAndTheTimerSheet()
	{
		SetUpMap();
		LaunchRequests.TakeTimerRequest().Returns(true, false);
		var host = Render<RadzenDialog>();

		var cut = Render<Home>();

		await cut.WaitForAssertionAsync(() => cut.Find("#tabCar").GetAttribute("aria-selected").Should().Be("true"));
		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().HaveCount(1));
	}

	/// <summary>
	/// Verifies that a tap on the map drops the pin on the map and shows the answer in the status block.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task MapClick_Tap_ShouldDropThePinAndShowTheAnswer()
	{
		var module = SetUpMap();
		AnswerChecks(SpotDecision.Create(Verdict.CantVerify, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var cut = Render<Home>();
		var map = cut.FindComponent<MapView>();

		await cut.InvokeAsync(() => map.Instance.OnMapClickAsync(50.83, 4.36));

		await cut.WaitForAssertionAsync(() => cut.Find(".hero-title").TextContent.Should().Be("Can't check right now"));
		cut.Find(".hero-sub").TextContent.Should().Be("The street list of your sector is not available.");
		module.Invocations["setPin"].Should().NotBeEmpty();
		cut.Find("#trackBtn").ClassList.Should().NotContain("active");
	}

	/// <summary>
	/// Verifies that while the picker is open the root has the picking class, the top bar is the picker header with the confirm bar
	/// below, a tap on the map moves the pin of the picker instead of checking a spot, and the map is told of the new layout.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Picker_Open_ShouldSwitchToPickerModeAndRouteMapTapsToThePin()
	{
		var module = SetUpMap();
		var cut = Render<Home>();
		var map = cut.FindComponent<MapView>();
		var picker = Resolve<PlacePickerViewModel>();

		await cut.InvokeAsync(() => picker.Start(PlaceKind.Home));

		await cut.WaitForAssertionAsync(() => cut.Find("#homeRoot").ClassList.Should().Contain("picking"));
		cut.Find("#pickerTitle").TextContent.Should().Be("Set home");
		cut.FindAll("#searchInput").Should().BeEmpty();
		await cut.InvokeAsync(() => map.Instance.OnMapClickAsync(50.83, 4.36));
		picker.Candidate.Should().Be(new GeoPoint(50.83, 4.36));
		cut.FindAll("#placeSave").Should().HaveCount(1);
		Resolve<SpotCheckViewModel>().Pin.Should().BeNull();
		await cut.WaitForAssertionAsync(() => module.Invocations["setCandidate"].Should().NotBeEmpty());
		await cut.WaitForAssertionAsync(() => module.Invocations["invalidateSize"].Should().NotBeEmpty());

		await cut.InvokeAsync(() => map.Instance.OnCandidateMovedAsync(50.84, 4.37));
		picker.Candidate.Should().Be(new GeoPoint(50.84, 4.37));
		await cut.Find("#placeCancel").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.Find("#homeRoot").ClassList.Should().NotContain("picking"));
		cut.Find("#searchInput").Should().NotBeNull();
	}

	/// <summary>
	/// Verifies that while a parking space is chosen the page shows the choice bar alone, draws the spaces, sends taps to the choice, and
	/// removes them when the choice closes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SpaceChoice_Open_ShouldSwitchTheLayoutAndRouteMapTapsToTheChoice()
	{
		var module = SetUpMap();
		var far = new GeoPoint(Here.Latitude + 0.0003, Here.Longitude);
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, "Free here", string.Empty));
		AnswerSpaces(Here, far);
		var cut = Render<Home>();
		var map = cut.FindComponent<MapView>();
		var choice = Resolve<SpaceChoiceViewModel>();

		await cut.InvokeAsync(() => choice.StartAsync());

		await cut.WaitForAssertionAsync(() => cut.Find("#homeRoot").ClassList.Should().Contain("picking"));
		cut.FindAll("#searchInput").Should().BeEmpty();
		cut.FindAll("#spaceChoice").Should().ContainSingle();
		await cut.WaitForAssertionAsync(() => module.Invocations["setSpaceChoice"].Should().NotBeEmpty());
		await cut.InvokeAsync(() => map.Instance.OnMapClickAsync(far.Latitude, far.Longitude));
		choice.Selected.Should().Be(far);
		Resolve<SpotCheckViewModel>().Pin.Should().BeNull();

		await cut.Find("#spaceNone").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.Find("#homeRoot").ClassList.Should().NotContain("picking"));
		cut.Find("#searchInput").Should().NotBeNull();
		await cut.WaitForAssertionAsync(() => module.Invocations["setSpaceChoice"][^1].Arguments[0].Should().BeNull());
	}

	/// <summary>
	/// Verifies that the layers button opens the layers sheet and collapses the sheet, and that the handle toggles the sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Click_LayersAndHandle_ShouldOpenTheLayersSheetAndToggleTheSheet()
	{
		SetUpMap();
		var host = Render<RadzenDialog>();
		var cut = Render<Home>();

		await cut.Find("#layersBtn").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll(".rz-dialog.app-sheet #layersPanel").Should().HaveCount(1));
		await cut.Find("#sheetHandle").ClickAsync();
		cut.Find("#sheet").ClassList.Should().Contain("compact");
		await cut.Find("#sheetHandle").ClickAsync();
		cut.Find("#sheet").ClassList.Should().NotContain("compact");
	}

	/// <summary>
	/// Verifies that choosing another tab covers the map with that tab's layer, hides what belongs to Here, never disposes or removes the map,
	/// and that the map is told to resize when Here comes back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Tabs_SelectOtherAndBack_ShouldKeepTheMapAndResizeItOnReturn()
	{
		var module = SetUpMap();
		var cut = Render<Home>();
		await cut.WaitForAssertionAsync(() => module.Invocations["observeSheet"].Should().NotBeEmpty());

		await cut.Find("#tabPlaces").ClickAsync();

		cut.Find("#homeRoot").ClassList.Should().Contain("away");
		cut.Find("#tabLayer #placesView").Should().NotBeNull();
		cut.Find("#tabPlaces").GetAttribute("aria-selected").Should().Be("true");
		cut.Find("#tabHere").GetAttribute("aria-selected").Should().Be("false");
		cut.FindAll("#map").Should().ContainSingle();
		module.VerifyNotInvoke("dispose");
		await cut.WaitForAssertionAsync(() => module.Invocations["invalidateSize"].Should().HaveCount(1));

		await cut.Find("#tabHere").ClickAsync();

		cut.Find("#homeRoot").ClassList.Should().NotContain("away");
		cut.FindAll("#tabLayer").Should().BeEmpty();
		await cut.WaitForAssertionAsync(() => module.Invocations["invalidateSize"].Should().HaveCount(2));
		module.VerifyNotInvoke("dispose");
	}

	/// <summary>
	/// Verifies that while the picker is open the tab bar is hidden, so that no tab is chosen halfway through setting a place.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Picker_Open_ShouldHideTheTabBar()
	{
		SetUpMap();
		var cut = Render<Home>();
		var picker = Resolve<PlacePickerViewModel>();

		await cut.InvokeAsync(() => picker.Start(PlaceKind.Work));

		await cut.WaitForAssertionAsync(() => cut.Find("#tabBar").ClassList.Should().Contain("hidden"));
		await cut.InvokeAsync(picker.Cancel);
		await cut.WaitForAssertionAsync(() => cut.Find("#tabBar").ClassList.Should().NotContain("hidden"));
	}

	/// <summary>
	/// Verifies that the sheet is hidden while it has nothing to show, and shown once "I parked here" is offered.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Sheet_NoContent_ShouldBeHiddenUntilThereIsSomethingToShow()
	{
		SetUpMap();
		AnswerChecks(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var cut = Render<Home>();
		cut.Find("#sheet").ClassList.Should().Contain("hidden");

		var map = cut.FindComponent<MapView>();
		await cut.InvokeAsync(() => map.Instance.OnMapClickAsync(50.83, 4.36));

		await cut.WaitForAssertionAsync(() => cut.Find("#sheet").ClassList.Should().NotContain("hidden"));
	}

	/// <summary>
	/// Verifies that "I parked here" saves the car and shows the Car tab.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkedHere_Tap_ShouldSaveTheCarAndShowTheCarTab()
	{
		SetUpMap();
		AnswerChecks(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var cut = Render<Home>();
		var map = cut.FindComponent<MapView>();
		await cut.InvokeAsync(() => map.Instance.OnMapClickAsync(50.83, 4.36));
		await cut.WaitForAssertionAsync(() => cut.FindAll("#parkedHere").Should().ContainSingle());

		await cut.Find("#parkedHere").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.Find("#tabCar").GetAttribute("aria-selected").Should().Be("true"));
		cut.Find("#carView").Should().NotBeNull();
		_ = Settings.Received(1).SaveCarAsync(Arg.Any<ParkingTracker.Domain.Features.Cars.ValueObjects.ParkedCar>());
	}

	/// <summary>
	/// Verifies that another action on the map drops a running address search: its request is cancelled, so its answer cannot move the map.
	/// </summary>
	/// <param name="action">What the user does while the search runs.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("drag")]
	[InlineData("track")]
	[InlineData("find")]
	[InlineData("car")]
	public async Task RunningSearch_AnotherActionOnTheMap_ShouldBeCancelled(string action)
	{
		SetUpMap();
		AnswerChecks(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var cut = Render<Home>();
		var map = cut.FindComponent<MapView>();
		await cut.InvokeAsync(() => map.Instance.OnMapClickAsync(50.83, 4.36));
		await cut.WaitForAssertionAsync(() => cut.FindAll("#parkedHere").Should().ContainSingle());
		await cut.Find("#parkedHere").ClickAsync();
		var requestToken = CancellationToken.None;
		Sender.Send(Arg.Any<SearchAddressQuery>(), Arg.Any<CancellationToken>()).Returns(call =>
		{
			requestToken = call.Arg<CancellationToken>();
			return new TaskCompletionSource<Result<SearchAddressResponse>>().Task.WaitAsync(requestToken);
		});
		Sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<FreeSpot>>(new Error("Search.Timeout", "offline")));
		var search = Resolve<SearchViewModel>();
		search.Text = "Example street";
		var searching = search.SubmitAsync();
		requestToken.IsCancellationRequested.Should().BeFalse();

		await cut.InvokeAsync(() => action switch
		{
			"drag" => map.Instance.OnPinMovedAsync(50.84, 4.37),
			"track" => cut.Find("#trackBtn").ClickAsync(),
			"find" => cut.Find("#findBtn").ClickAsync(),
			_ => ShowCar(),
		});

		requestToken.IsCancellationRequested.Should().BeTrue();
		await searching;

		Task ShowCar()
		{
			Resolve<CarViewModel>().ShowOnMap();
			return Task.CompletedTask;
		}
	}

	/// <summary>
	/// Verifies that disposing the page disposes the map module.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Dispose_Page_ShouldDisposeTheMapModule()
	{
		var module = SetUpMap();
		Render<Home>();

		await DisposeComponentsAsync();

		module.VerifyInvoke("dispose");
	}
	#endregion
}
