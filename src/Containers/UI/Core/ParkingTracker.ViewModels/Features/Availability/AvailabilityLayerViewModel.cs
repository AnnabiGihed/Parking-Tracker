using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Queries.GetAvailableSurfaces;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ViewModels.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The map layer of the streets where a spot was freed recently (ADR-0045 section 7). It is off until the driver turns it on
///              and hidden while the server says the feature is off. The choice is saved with the account (<c>showAvailabilityLayer</c>) and
///              held in memory only. While the layer shows, it reads the answer again when the lifetime the server gave ends, and it stops
///              while the app is in the background. The status line tells three cases apart: not enabled in the area, no spot freed
///              recently, and could not load. Timers, configuration changes and screen calls reach it from several threads, so its state
///              changes under one lock that is never held across an await, and an answer that is no longer the newest is never drawn.
/// </summary>
public sealed class AvailabilityLayerViewModel : ViewModelBase, IDisposable
{
	#region Constants
	/// <summary>
	/// The name of the layer for the map script.
	/// </summary>
	public const string LayerName = "availability";

	/// <summary>
	/// The share of the view that is read beyond its edges, so that a small pan does not read again.
	/// </summary>
	private const double LoadPadding = 0.1;
	#endregion

	#region Fields
	/// <summary>
	/// Sends the read of the available surfaces.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The client configuration, which says whether the server runs availability.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// Tells whether the phone is online.
	/// </summary>
	private readonly INetworkStatus network;

	/// <summary>
	/// Tells whether the app is on screen.
	/// </summary>
	private readonly IAppVisibility visibility;

	/// <summary>
	/// The preferences endpoint of the account, which keeps the choice to show the layer.
	/// </summary>
	private readonly IPreferencesClient preferences;

	/// <summary>
	/// Says when the account data was reset, which happens at a sign-in, a sign-out and a deletion.
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// The clock of the timers.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Cancels the reads when the view model is disposed.
	/// </summary>
	private readonly CancellationTokenSource lifetime = new();

	/// <summary>
	/// The token of <see cref="lifetime"/>, kept so that a call after disposal sees a cancelled token and not an exception.
	/// </summary>
	private readonly CancellationToken stopped;

	/// <summary>
	/// Guards the state below; it is never held across an await.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// Waits for the map to stop moving before reading.
	/// </summary>
	private ITimer? debounce;

	/// <summary>
	/// Fires when the lifetime of the last answer ends.
	/// </summary>
	private ITimer? refresh;

	/// <summary>
	/// The view of the map, or <see langword="null"/> before the first one.
	/// </summary>
	private (MapBounds Bounds, double Zoom)? view;

	/// <summary>
	/// The box of the last successful read.
	/// </summary>
	private MapBounds? loadedBox;

	/// <summary>
	/// Counts the reads and the clears, so that a late answer of an older one is dropped.
	/// </summary>
	private int sequence;

	/// <summary>
	/// Counts the choices and the resets, so that a read of the saved choice that started earlier never overwrites a newer one.
	/// </summary>
	private int choice;

	/// <summary>
	/// Tells whether the app is in the background, where nothing is read.
	/// </summary>
	private bool inBackground;

	/// <summary>
	/// Tells whether the view model was disposed, after which it does nothing.
	/// </summary>
	private bool disposed;

	/// <summary>
	/// Tells whether the driver turned the layer on.
	/// </summary>
	private bool isOn;

	/// <summary>
	/// The line of the layers sheet.
	/// </summary>
	private string statusText = string.Empty;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityLayerViewModel"/> class.
	/// </summary>
	/// <param name="sender">Sends the read of the available surfaces.</param>
	/// <param name="config">The client configuration, which says whether the server runs availability.</param>
	/// <param name="network">Tells whether the phone is online.</param>
	/// <param name="visibility">Tells whether the app is on screen.</param>
	/// <param name="preferences">The preferences endpoint of the account, which keeps the choice to show the layer.</param>
	/// <param name="resetNotice">Says when the account data was reset.</param>
	/// <param name="clock">The clock of the timers.</param>
	public AvailabilityLayerViewModel(ISender sender, IClientConfigProvider config, INetworkStatus network, IAppVisibility visibility, IPreferencesClient preferences, AccountDataResetNotice resetNotice, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(network);
		ArgumentNullException.ThrowIfNull(visibility);
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(resetNotice);
		ArgumentNullException.ThrowIfNull(clock);
		this.sender = sender;
		this.config = config;
		this.network = network;
		this.visibility = visibility;
		this.preferences = preferences;
		this.resetNotice = resetNotice;
		this.clock = clock;
		stopped = lifetime.Token;
		config.Changed += OnConfigChanged;
		resetNotice.DataReset += OnReset;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the driver turned the layer on.
	/// </summary>
	public bool IsOn
	{
		get
		{
			lock (gate)
			{
				return isOn;
			}
		}
	}

	/// <summary>
	/// Gets a value indicating whether the layer is offered at all: the server runs availability.
	/// </summary>
	public bool IsOffered => config.Current.Availability;

	/// <summary>
	/// Gets the line of the layers sheet that says what the layer shows, or an empty text while it is off or hidden.
	/// </summary>
	public string StatusText
	{
		get
		{
			lock (gate)
			{
				return statusText;
			}
		}
	}
	#endregion

	#region Events
	/// <summary>
	/// Occurs when the layer must be drawn or cleared; it can be raised from any thread, one drawing at a time and never an older one after a newer.
	/// </summary>
	public event EventHandler<MapLayerUpdateEventArgs>? LayerUpdated;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the choice to show the layer from the account. A read that fails leaves the layer off, and a choice made while the read ran wins.
	/// </summary>
	/// <returns>A task that completes when the choice is known.</returns>
	public async Task LoadSwitchAsync()
	{
		int asked;
		lock (gate)
		{
			asked = choice;
		}

		var read = await preferences.GetAsync(stopped).ConfigureAwait(false);
		var changed = false;
		lock (gate)
		{
			if (!disposed && read.IsSuccess && choice == asked)
			{
				isOn = read.Value.ShowAvailabilityLayer == true;
				changed = true;
			}
		}

		if (changed)
		{
			NotifyChanged();
			await RefreshAsync().ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Turns the layer on or off, saves the choice with the account and reads or clears the layer. When the save fails the choice stays for this
	/// session, as the other layer switches do, and the status line says that it was not saved.
	/// </summary>
	/// <param name="newValue">Whether the layer is on.</param>
	/// <returns>A task that completes when the layer was read or cleared.</returns>
	public async Task SetOnAsync(bool newValue)
	{
		lock (gate)
		{
			choice++;
			isOn = newValue;
		}

		NotifyChanged();
		var saved = await preferences.SaveAsync(new PreferencesDocument(null, ShowAvailabilityLayer: newValue), stopped).ConfigureAwait(false);
		await RefreshAsync().ConfigureAwait(false);
		if (saved.IsFailure)
		{
			SetStatus(AvailabilityTexts.SaveFailed);
		}
	}

	/// <summary>
	/// Takes the new view of the map; the layer is read again after a pause, when the view left the box that was read or dropped below the zoom
	/// where streets are drawn.
	/// </summary>
	/// <param name="bounds">The visible area.</param>
	/// <param name="zoom">The zoom level.</param>
	public void HandleViewChanged(MapBounds bounds, double zoom)
	{
		ArgumentNullException.ThrowIfNull(bounds);
		lock (gate)
		{
			if (disposed)
			{
				return;
			}

			view = (bounds, zoom);
			debounce?.Dispose();
			debounce = null;
			if (!isOn || !IsOffered)
			{
				return;
			}

			debounce = clock.CreateTimer(OnDebounceTimer, null, LayerRules.Debounce, Timeout.InfiniteTimeSpan);
		}
	}

	/// <summary>
	/// Stops reading while the app is not on screen.
	/// </summary>
	public void PauseForBackground()
	{
		lock (gate)
		{
			inBackground = true;
			refresh?.Dispose();
			refresh = null;
			sequence++;
		}
	}

	/// <summary>
	/// Reads the layer again when the app comes back on screen.
	/// </summary>
	/// <returns>A task that completes when the layer was read or cleared.</returns>
	public Task ResumeFromBackgroundAsync()
	{
		lock (gate)
		{
			inBackground = false;
		}

		return RefreshAsync();
	}

	/// <summary>
	/// Reads the layer for the view of the map and draws it, or clears it when it must not show. An answer that is no longer the newest is dropped.
	/// </summary>
	/// <returns>A task that completes when the layer was read or cleared.</returns>
	public async Task RefreshAsync()
	{
		var plan = PlanRefresh();
		if (plan.Box is not { } box)
		{
			Show(plan.Sequence, plan.Status, [], null);
			return;
		}

		var result = await sender.Send(new GetAvailableSurfacesQuery(box.South, box.West, box.North, box.East), stopped).ConfigureAwait(false);
		if (result.IsFailure)
		{
			Show(plan.Sequence, ResourceText.Format(AvailabilityTexts.StatusFailed, MapFailureTexts.Reason(result.Error.Code)), [], null, AvailabilityRules.DefaultLifetime);
			return;
		}

		var answer = result.Value;
		var showing = answer.State == AvailabilityLayerState.Showing;
		Show(plan.Sequence, StatusOf(answer.State), showing ? MapLayerDrawings.Available(answer.Surfaces) : [], box, answer.Lifetime > TimeSpan.Zero ? answer.Lifetime : AvailabilityRules.DefaultLifetime);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		config.Changed -= OnConfigChanged;
		resetNotice.DataReset -= OnReset;
		lock (gate)
		{
			if (disposed)
			{
				return;
			}

			disposed = true;
			sequence++;
			debounce?.Dispose();
			refresh?.Dispose();
		}

		lifetime.Cancel();
		lifetime.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Decides what a refresh does and takes its sequence number, under the lock.
	/// </summary>
	/// <returns>The box to read, or <see langword="null"/> when the layer must be cleared, with the status line to show.</returns>
	private (int Sequence, MapBounds? Box, string Status) PlanRefresh()
	{
		lock (gate)
		{
			refresh?.Dispose();
			refresh = null;
			var mine = ++sequence;
			if (disposed || !isOn || !IsOffered || inBackground || view is not { } current || current.Zoom < LayerRules.StreetsMinZoom)
			{
				return (mine, null, string.Empty);
			}

			return network.IsOnline ? (mine, current.Bounds.Pad(LoadPadding), string.Empty) : (mine, null, MapTexts.StatusOffline);
		}
	}

	/// <summary>
	/// Writes the status line of an answer.
	/// </summary>
	/// <param name="state">The state of the answer.</param>
	/// <returns>The text, or an empty text when the layer is off.</returns>
	private static string StatusOf(AvailabilityLayerState state)
	{
		return state switch
		{
			AvailabilityLayerState.Showing => AvailabilityTexts.StatusShowing,
			AvailabilityLayerState.NoRecentSpot => AvailabilityTexts.StatusNoRecentSpot,
			AvailabilityLayerState.NotEnabled => AvailabilityTexts.StatusNotEnabled,
			_ => string.Empty,
		};
	}

	/// <summary>
	/// Shows the result of a refresh unless a newer one started, and arms the next read while the layer is on and offered. Drawing happens
	/// under the lock so that two answers can never be drawn out of order; the handlers only forward the drawing to the screen.
	/// </summary>
	/// <param name="mine">The sequence number the refresh took.</param>
	/// <param name="status">The status line.</param>
	/// <param name="surfaces">The surfaces to draw; none clears the layer.</param>
	/// <param name="box">The box that was read, or <see langword="null"/> when nothing was read.</param>
	/// <param name="next">The time until the next read, or <see langword="null"/> when none is due.</param>
	private void Show(int mine, string status, IReadOnlyList<MapSurface> surfaces, MapBounds? box, TimeSpan? next = null)
	{
		lock (gate)
		{
			if (disposed || mine != sequence)
			{
				return;
			}

			loadedBox = box;
			statusText = status;
			LayerUpdated?.Invoke(this, new MapLayerUpdateEventArgs(LayerName, surfaces, []));
			if (next is { } after && isOn && IsOffered && !inBackground)
			{
				refresh = clock.CreateTimer(OnRefreshTimer, null, after, Timeout.InfiniteTimeSpan);
			}
		}

		NotifyChanged();
	}

	/// <summary>
	/// Sets the status line without touching the drawing.
	/// </summary>
	/// <param name="text">The text.</param>
	private void SetStatus(string text)
	{
		lock (gate)
		{
			statusText = text;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Starts a refresh from a timer or an event and observes its failure, so that nothing goes unobserved: a failure clears the layer and says so.
	/// </summary>
	private void StartRefresh()
	{
		_ = ObserveAsync(RefreshAsync);
	}

	/// <summary>
	/// Clears what the previous account showed, then reads the choice of the account that is signed in now; without one the layer stays off.
	/// </summary>
	/// <returns>A task that completes when the choice was read.</returns>
	private async Task ReloadForAccountAsync()
	{
		await RefreshAsync().ConfigureAwait(false);
		await LoadSwitchAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Runs a refresh whose caller does not wait for it. A cancellation after disposal is ignored; any other failure is shown as "could not load".
	/// </summary>
	/// <param name="refreshing">The refresh.</param>
	/// <returns>A task that never fails.</returns>
	private async Task ObserveAsync(Func<Task> refreshing)
	{
		try
		{
			await refreshing().ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The view model was disposed while the read ran.
		}
#pragma warning disable CA1031 // A refresh that nobody awaits must not fault unobserved.
		catch (Exception)
#pragma warning restore CA1031
		{
			SetStatus(ResourceText.Format(AvailabilityTexts.StatusFailed, MapFailureTexts.Reason(string.Empty)));
		}
	}

	/// <summary>
	/// Reads again after the pause when the map left the box that was read or dropped below the zoom of the streets, and does nothing while the
	/// layer is off or not offered.
	/// </summary>
	/// <param name="state">Not used.</param>
	private void OnDebounceTimer(object? state)
	{
		lock (gate)
		{
			if (disposed || !isOn || !IsOffered || view is not { } shown)
			{
				return;
			}

			var inside = loadedBox is { } box
				&& shown.Bounds.South >= box.South && shown.Bounds.North <= box.North && shown.Bounds.West >= box.West && shown.Bounds.East <= box.East;
			if (inside && shown.Zoom >= LayerRules.StreetsMinZoom)
			{
				return;
			}
		}

		StartRefresh();
	}

	/// <summary>
	/// Reads again when the lifetime of the last answer ended and the app is on screen.
	/// </summary>
	/// <param name="state">Not used.</param>
	private void OnRefreshTimer(object? state)
	{
		lock (gate)
		{
			if (disposed || inBackground || !visibility.IsVisible)
			{
				return;
			}
		}

		StartRefresh();
	}

	/// <summary>
	/// Reads or clears the layer when the server turned the feature on or off.
	/// </summary>
	/// <param name="sender">The configuration provider.</param>
	/// <param name="e">Not used.</param>
	private void OnConfigChanged(object? sender, EventArgs e)
	{
		NotifyChanged();
		StartRefresh();
	}

	/// <summary>
	/// Forgets the choice of the account that left and clears the layer.
	/// </summary>
	/// <param name="sender">The notice.</param>
	/// <param name="e">Not used.</param>
	private void OnReset(object? sender, EventArgs e)
	{
		lock (gate)
		{
			choice++;
			isOn = false;
		}

		_ = ObserveAsync(ReloadForAccountAsync);
	}
	#endregion
}
