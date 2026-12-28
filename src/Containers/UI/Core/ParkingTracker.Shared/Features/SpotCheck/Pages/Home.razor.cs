using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Shared.Features.Car.Components;
using ParkingTracker.Shared.Features.MapLayers.Components;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.OccupiedSpaces;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using ParkingTracker.ViewModels.Features.SpotCheck.Tracking;
using ParkingTracker.ViewModels.Features.Vehicles;

namespace ParkingTracker.Shared.Features.SpotCheck.Pages;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The only page of the app: the map with its controls, the verdict banner, the search bar, the bottom sheet, the tab bar with
///              the layer of the other tabs, and the dialogs. The map and the content of the Here tab stay mounted under every tab; the
///              page tells the map when the Here tab comes back, so that it redraws. It joins the view models to the map: it draws the markers and layers the view models
///              publish, carries out their requests to move the map, and passes the map's events back to them. It holds no
///              parking rules.
/// </summary>
public sealed partial class Home : ComponentBase, IDisposable
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the spot check, which follows the position and holds the answer.
	/// </summary>
	[Inject]
	public SpotCheckViewModel Spot { get; set; } = null!;

	/// <summary>
	/// Gets or sets the card.
	/// </summary>
	[Inject]
	public CardViewModel Card { get; set; } = null!;

	/// <summary>
	/// Gets or sets the parked car.
	/// </summary>
	[Inject]
	public CarViewModel Car { get; set; } = null!;

	/// <summary>
	/// Gets or sets the map layers.
	/// </summary>
	[Inject]
	public MapLayersViewModel Layers { get; set; } = null!;

	/// <summary>
	/// Gets or sets the layer of the streets where a spot was freed recently.
	/// </summary>
	[Inject]
	public AvailabilityLayerViewModel Availability { get; set; } = null!;

	/// <summary>
	/// Gets or sets the layer of occupied parking spaces.
	/// </summary>
	[Inject]
	public OccupiedSpacesLayerViewModel Occupied { get; set; } = null!;

	/// <summary>
	/// Gets or sets what the phone asked at launch, such as the "Start timer" action of the parking alert.
	/// </summary>
	[Inject]
	public LaunchRequestRouter Launch { get; set; } = null!;

	/// <summary>
	/// Gets or sets the map layers sheet, which the layers button opens.
	/// </summary>
	[Inject]
	public LayersSheetViewModel LayersSheet { get; set; } = null!;

	/// <summary>
	/// Gets or sets the location permission flow.
	/// </summary>
	[Inject]
	public LocationPermissionViewModel Permission { get; set; } = null!;

	/// <summary>
	/// Gets or sets the search bar, whose list of matches closes when the map is tapped.
	/// </summary>
	[Inject]
	public SearchViewModel Search { get; set; } = null!;

	/// <summary>
	/// Gets or sets the map picker that sets Home and Work; while it is open, the map shows its pin and a tap moves it.
	/// </summary>
	[Inject]
	public PlacePickerViewModel Picker { get; set; } = null!;

	/// <summary>
	/// Gets or sets the choice of the parking space of the car; while it is open, the map shows the spaces and a tap picks one.
	/// </summary>
	[Inject]
	public SpaceChoiceViewModel SpaceChoice { get; set; } = null!;

	/// <summary>
	/// Gets or sets the saved vehicle, read at start so that the Account tab shows it.
	/// </summary>
	[Inject]
	public VehicleViewModel Vehicle { get; set; } = null!;

	/// <summary>
	/// Gets or sets the saved places, read at start so that the Places tab shows them.
	/// </summary>
	[Inject]
	public PlacesViewModel Places { get; set; } = null!;

	/// <summary>
	/// Gets or sets the tab shell, which says whether the Here tab is shown.
	/// </summary>
	[Inject]
	public ShellViewModel Tabs { get; set; } = null!;
	#endregion

	#region Fields
	/// <summary>
	/// The map component, which holds the script.
	/// </summary>
	private MapView? map;

	/// <summary>
	/// The element of the bottom sheet, whose height the map script follows.
	/// </summary>
	private ElementReference sheet;

	/// <summary>
	/// Whether the bottom sheet is collapsed to its headline.
	/// </summary>
	private bool sheetCompact;

	/// <summary>
	/// Whether the map exists, so that the markers can be drawn.
	/// </summary>
	private bool mapReady;

	/// <summary>
	/// The fix of the user as last drawn on the map.
	/// </summary>
	private PositionFix? drawnMe;

	/// <summary>
	/// The pin as last drawn on the map.
	/// </summary>
	private GeoPoint? drawnPin;

	/// <summary>
	/// The marker of the place being chosen in the picker, as last drawn on the map.
	/// </summary>
	private GeoPoint? drawnCandidate;

	/// <summary>
	/// Whether the layout was last drawn for the picker, and for a tab other than Here, so that the map is told when either changes.
	/// </summary>
	private (bool Picking, bool Away) layout;

	/// <summary>
	/// The nearest free spot as last drawn on the map.
	/// </summary>
	private GeoPoint? drawnTarget;

	/// <summary>
	/// The parked car as last drawn on the map.
	/// </summary>
	private GeoPoint? drawnCar;

	/// <summary>
	/// Whether the zone image was last shown.
	/// </summary>
	private bool drawnZoneImage;

	/// <summary>
	/// The parking spaces and the selected one as last drawn on the map.
	/// </summary>
	private (IReadOnlyList<GeoPoint>? Spaces, GeoPoint? Selected) drawnChoice;

	/// <summary>
	/// What the markup of this page shows that comes from the view models, as last rendered: picker or space choice open, following, tab other than Here.
	/// </summary>
	private (bool Picking, bool Tracking, bool Away) renderedKey;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override async Task OnInitializedAsync()
	{
		await Card.RefreshLineAsync();
		await Car.LoadAsync();
		await Vehicle.LoadAsync();
		await Places.LoadAsync();
		await Layers.LoadSwitchesAsync();
		await Availability.LoadSwitchAsync();
	}

	/// <inheritdoc />
	protected override void OnInitialized()
	{
		Spot.Changed += OnStateChanged;
		Spot.Nearest.Changed += OnStateChanged;
		Car.Changed += OnStateChanged;
		Layers.Changed += OnStateChanged;
		Picker.Changed += OnPickerChanged;
		SpaceChoice.Changed += OnPickerChanged;
		Tabs.Changed += OnStateChanged;
		Spot.ViewRequested += OnViewRequested;
		Spot.FitRequested += OnFitRequested;
		Spot.LocationFailed += OnLocationFailed;
		Car.ShowRequested += OnCarShowRequested;
		Layers.LayerUpdated += OnLayerUpdated;
		Availability.LayerUpdated += OnLayerUpdated;
		Occupied.LayerUpdated += OnLayerUpdated;
		Card.CardSaved += OnCardSaved;
		Permission.ForegroundGranted += OnForegroundGranted;
		Launch.Start();
	}

	/// <inheritdoc />
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		// Switching to the picker, to the space choice or to another tab hides the sheet and the controls, and the Here tab coming back shows them again, so
		// Leaflet is told that its surroundings changed.
		await base.OnAfterRenderAsync(firstRender);
		var current = (MapIsBusy, Tabs.Current != AppTab.Here);
		if (mapReady && layout != current)
		{
			layout = current;
			try
			{
				await map!.Script.InvalidateSizeAsync();
			}
			catch (JSException)
			{
				// The map only redraws its tiles late; the page must not fail because the script refused the call.
			}
			catch (JSDisconnectedException)
			{
				// The page is gone (the app was closed or restarted), so there is no map left to resize.
			}
		}
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Starts everything that needs the map once it exists: the layers, the markers and the tracking.
	/// </summary>
	/// <returns>A task that completes when the start finished.</returns>
	private async Task OnMapReadyAsync()
	{
		mapReady = true;
		await map!.Script.ObserveSheetAsync(sheet);
		Layers.Start();
		await SyncMapAsync();
		await Spot.StartTrackingAsync();
		await Permission.RefreshAsync();
	}

	/// <summary>
	/// Handles a tap on the map: while the picker is open it moves the pin of the picker, while a parking space is chosen it picks the space; otherwise it closes the list of matches and
	/// drops the pin.
	/// </summary>
	/// <param name="point">The place that was tapped.</param>
	/// <returns>A task that completes when the spot was checked.</returns>
	private Task OnMapClickAsync(GeoPoint point)
	{
		if (Picker.IsActive)
		{
			Picker.MoveCandidate(point);
			return Task.CompletedTask;
		}

		if (SpaceChoice.IsActive)
		{
			SpaceChoice.Pick(point);
			return Task.CompletedTask;
		}

		Search.CloseList();
		return Spot.HandleMapClickAsync(point);
	}

	/// <summary>
	/// Handles the end of a drag of the pin; a running address search is dropped.
	/// </summary>
	/// <param name="point">The place the pin was dropped on.</param>
	/// <returns>A task that completes when the spot was checked.</returns>
	private Task OnPinMovedAsync(GeoPoint point)
	{
		Search.CloseList();
		return Spot.HandlePinMovedAsync(point);
	}

	/// <summary>
	/// Handles the end of a drag of the picker's pin. The marker is already where it was dropped, so it is not drawn again.
	/// </summary>
	/// <param name="point">The place the pin was dropped on.</param>
	/// <returns>A task that completes when the picker took the place.</returns>
	private Task OnCandidateMovedAsync(GeoPoint point)
	{
		drawnCandidate = point;
		Picker.MoveCandidate(point);
		return Task.CompletedTask;
	}

	/// <summary>
	/// Passes a move of the map to the layers and to the layer of recently freed spots.
	/// </summary>
	/// <param name="change">The new area and zoom level.</param>
	private void OnViewChanged(MapViewChange change)
	{
		Layers.HandleViewChanged(change.Bounds, change.Zoom);
		Availability.HandleViewChanged(change.Bounds, change.Zoom);
		Occupied.HandleViewChanged(change.Bounds, change.Zoom);
	}

	/// <summary>
	/// Passes a popup button to the layers, which open the link.
	/// </summary>
	/// <param name="action">The button that was pressed.</param>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	private Task OnPopupActionAsync(MapPopupAction action) => Layers.HandlePopupActionAsync(action.Kind, action.Id);

	/// <summary>
	/// Handles the layers button: opens the layers sheet.
	/// </summary>
	private void OnOpenLayers() => LayersSheet.Open();

	/// <summary>
	/// Handles the button that follows the position; a running address search is dropped, because its answer would stop the following.
	/// </summary>
	/// <returns>A task that completes when the tracking changed.</returns>
	private Task OnToggleTrackingAsync()
	{
		Search.CloseList();
		return Spot.ToggleTrackingAsync();
	}

	/// <summary>
	/// Handles "Find free parking": drops a running address search, which would move the map away, expands the sheet and searches.
	/// </summary>
	/// <returns>A task that completes when the search ended.</returns>
	private Task OnFindAsync()
	{
		Search.CloseList();
		sheetCompact = false;
		return Spot.FindFreeParkingAsync();
	}

	/// <summary>
	/// Handles the handle of the bottom sheet.
	/// </summary>
	private void OnToggleSheet() => sheetCompact = !sheetCompact;
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gets a value indicating whether the place picker or the space choice owns the map, which hides the search bar, the controls, the sheet and the tab bar.
	/// </summary>
	private bool MapIsBusy => Picker.IsActive || SpaceChoice.IsActive;

	/// <summary>
	/// Gets a value indicating whether the bottom sheet has anything to show: the "I parked here" action or the nearest-spot block. An empty sheet is hidden
	/// (not removed) so that the element the map script observes stays in the page and the observer sees the sheet grow when it appears.
	/// </summary>
	private bool SheetHasContent => Spot.Status.ShowParkedHere || Spot.Nearest.State != NearestSpotState.Hidden;

	/// <summary>
	/// Draws what changed on the map and renders the page again.
	/// </summary>
	/// <param name="sender">The view model that changed.</param>
	/// <param name="e">Not used.</param>
	private void OnStateChanged(object? sender, EventArgs e)
	{
		_ = InvokeAsync(async () =>
		{
			await SyncMapAsync();

			// The parts of the page own their own updates; only what Home itself shows renders it again, so a fix every second does not.
			var key = (MapIsBusy, Spot.IsTracking, Tabs.Current != AppTab.Here);
			if (key != renderedKey)
			{
				renderedKey = key;
				StateHasChanged();
			}
		});
	}

	/// <summary>
	/// Closes the list of matches of the search bar when the picker or the space choice opens, which replaces the search bar, and
	/// draws what changed.
	/// </summary>
	/// <param name="sender">The picker or the space choice.</param>
	/// <param name="e">Not used.</param>
	private void OnPickerChanged(object? sender, EventArgs e)
	{
		if (MapIsBusy)
		{
			Search.CloseList();
		}

		OnStateChanged(sender, e);
	}

	/// <summary>
	/// Moves the map as a view model asked.
	/// </summary>
	/// <param name="sender">The spot check.</param>
	/// <param name="e">The request.</param>
	private void OnViewRequested(object? sender, ValueEventArgs<MapViewRequest> e)
	{
		var request = e.Value;
		_ = InvokeAsync(() => mapReady ? ShowViewAsync(request) : Task.CompletedTask);
	}

	/// <summary>
	/// Zooms the map to two places as the spot check asked.
	/// </summary>
	/// <param name="sender">The spot check.</param>
	/// <param name="e">The request.</param>
	private void OnFitRequested(object? sender, ValueEventArgs<MapFitRequest> e)
	{
		var request = e.Value;
		_ = InvokeAsync(() => mapReady ? map!.Script.FitBoundsAsync(request.First, request.Second).AsTask() : Task.CompletedTask);
	}

	/// <summary>
	/// Shows the car on the map with its popup open, as the Car tab asked; a running address search is dropped, because its answer would move
	/// the map away from the car.
	/// </summary>
	/// <param name="sender">The car view model.</param>
	/// <param name="e">The request.</param>
	private void OnCarShowRequested(object? sender, ValueEventArgs<MapViewRequest> e)
	{
		Search.CloseList();
		var request = e.Value;
		_ = InvokeAsync(async () =>
		{
			if (!mapReady)
			{
				return;
			}

			await ShowViewAsync(request);
			await map!.Script.SetCarAsync(request.Center, Car.PopupHtml);
			await map.Script.OpenCarPopupAsync();
		});
	}

	/// <summary>
	/// Draws a layer the layers view model published.
	/// </summary>
	/// <param name="sender">The layers view model.</param>
	/// <param name="e">The layer and its content.</param>
	private void OnLayerUpdated(object? sender, MapLayerUpdateEventArgs e)
	{
		_ = InvokeAsync(async () =>
		{
			if (!mapReady)
			{
				return;
			}

			await map!.Script.DrawSurfacesAsync(e.Layer, e.Surfaces);
			await map.Script.DrawPointsAsync(e.Layer + ":points", e.Points);
		});
	}

	/// <summary>
	/// Checks the spot and the layers again after a card was saved, and starts following the user after the first card.
	/// </summary>
	/// <param name="sender">The card view model.</param>
	/// <param name="e">Whether it was the first card.</param>
	private void OnCardSaved(object? sender, ValueEventArgs<bool> e)
	{
		var first = e.Value;
		_ = InvokeAsync(async () =>
		{
			await Spot.RecheckAsync();
			await Layers.RefreshAsync();
			if (first && !Spot.IsTracking)
			{
				await Spot.StartTrackingAsync();
			}
		});
	}

	/// <summary>
	/// Refreshes the permission banner after the position could not be read.
	/// </summary>
	/// <param name="sender">The spot check.</param>
	/// <param name="e">Not used.</param>
	private void OnLocationFailed(object? sender, EventArgs e)
	{
		_ = InvokeAsync(() => Permission.RefreshAsync());
	}

	/// <summary>
	/// Starts following the user once the foreground permission was given.
	/// </summary>
	/// <param name="sender">The permission view model.</param>
	/// <param name="e">Not used.</param>
	private void OnForegroundGranted(object? sender, EventArgs e)
	{
		_ = InvokeAsync(() => Spot.StartTrackingAsync());
	}

	/// <summary>
	/// Moves the map as a request says: to an exact zoom level, or to at least a zoom level.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>A task that completes when the map was moved.</returns>
	private async Task ShowViewAsync(MapViewRequest request)
	{
		var script = map!.Script;
		if (request.OnlyZoomIn && request.Zoom is { } minimumZoom)
		{
			await script.SetViewAtLeastAsync(request.Center, minimumZoom);
			return;
		}

		if (request.Zoom is null)
		{
			// A follow request arrives with every fix; the script pans only when the user nears the edge of the view.
			await script.FollowToAsync(request.Center);
			return;
		}

		await script.SetViewAsync(request.Center, request.Zoom);
	}

	/// <summary>
	/// Brings the markers and the zone image on the map in line with the view models, drawing only what changed.
	/// </summary>
	/// <returns>A task that completes when the map was updated.</returns>
	private async Task SyncMapAsync()
	{
		if (!mapReady)
		{
			return;
		}

		var script = map!.Script;
		if (!ReferenceEquals(drawnMe, Spot.Me))
		{
			drawnMe = Spot.Me;
			await script.SetMeAsync(drawnMe?.Fix.Point, drawnMe?.Fix.AccuracyMetres ?? 0);
		}

		if (drawnPin != Spot.Pin)
		{
			drawnPin = Spot.Pin;
			await script.SetPinAsync(drawnPin);
		}

		if (drawnCandidate != Picker.Candidate)
		{
			drawnCandidate = Picker.Candidate;
			await script.SetCandidateAsync(drawnCandidate);
		}

		var choice = SpaceChoice.IsActive ? (Spaces: SpaceChoice.Spaces, SpaceChoice.Selected) : default((IReadOnlyList<GeoPoint>? Spaces, GeoPoint? Selected));
		if (!ReferenceEquals(drawnChoice.Spaces, choice.Spaces) || drawnChoice.Selected != choice.Selected)
		{
			drawnChoice = choice;
			await script.SetSpaceChoiceAsync(choice.Spaces, choice.Selected);
		}

		var target = Spot.Nearest.State == NearestSpotState.Found ? Spot.Nearest.Best?.Point : null;
		if (drawnTarget != target)
		{
			drawnTarget = target;
			await script.SetTargetAsync(target);
		}

		var car = Car.Car?.Point;
		if (drawnCar != car)
		{
			drawnCar = car;
			await script.SetCarAsync(car, Car.PopupHtml);
		}

		if (drawnZoneImage != Layers.ZoneImageVisible)
		{
			drawnZoneImage = Layers.ZoneImageVisible;
			await script.ShowZonesWmsAsync(drawnZoneImage);
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		Spot.Changed -= OnStateChanged;
		Spot.Nearest.Changed -= OnStateChanged;
		Car.Changed -= OnStateChanged;
		Layers.Changed -= OnStateChanged;
		Picker.Changed -= OnPickerChanged;
		SpaceChoice.Changed -= OnPickerChanged;
		Tabs.Changed -= OnStateChanged;
		Spot.ViewRequested -= OnViewRequested;
		Spot.FitRequested -= OnFitRequested;
		Spot.LocationFailed -= OnLocationFailed;
		Car.ShowRequested -= OnCarShowRequested;
		Layers.LayerUpdated -= OnLayerUpdated;
		Availability.LayerUpdated -= OnLayerUpdated;
		Occupied.LayerUpdated -= OnLayerUpdated;
		Card.CardSaved -= OnCardSaved;
		Permission.ForegroundGranted -= OnForegroundGranted;
		Launch.Dispose();
		GC.SuppressFinalize(this);
	}
	#endregion
}
