using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Queries.ReadOccupiedSpaces;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ViewModels.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Draws the occupied parking spaces in red over the white points of the parking spaces layer (ADR-0054). It follows the switch of
///              that layer, reads again every minute while the map is on screen, and removes the points when they can no longer be trusted: after
///              a failed read, off line, off screen for the next read, below the zoom of the spaces, or when the account changed.
/// </summary>
public sealed class OccupiedSpacesLayerViewModel : ViewModelBase, IDisposable
{
	#region Constants
	/// <summary>
	/// The name of the layer in the map script.
	/// </summary>
	public const string LayerName = "occupied";

	/// <summary>
	/// The part of the view that is read around it, so that a small pan shows points at once.
	/// </summary>
	private const double LoadPadding = 0.1;
	#endregion

	#region Static Instances
	/// <summary>
	/// The time between two reads while the map stays where it is.
	/// </summary>
	public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);
	#endregion

	#region Fields
	/// <summary>
	/// Sends the read to its handler.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The client configuration, which says whether the server offers the feature.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The map layers, whose switch for the parking spaces this layer follows.
	/// </summary>
	private readonly MapLayersViewModel layers;

	/// <summary>
	/// The status of the network.
	/// </summary>
	private readonly INetworkStatus network;

	/// <summary>
	/// Says when the account data was reset.
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// The clock of the timers.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Cancels the running read when the view model is disposed.
	/// </summary>
	private readonly CancellationTokenSource lifetime = new();

	/// <summary>
	/// The token of <see cref="lifetime"/>, kept because the source cannot be asked for it after it was disposed.
	/// </summary>
	private readonly CancellationToken stopped;

	/// <summary>
	/// Guards the state below; it is never held across an await.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The one timer: the short wait after a move of the map, or the next read.
	/// </summary>
	private ITimer? next;

	/// <summary>
	/// What the map shows, or <see langword="null"/> before the first report.
	/// </summary>
	private (MapBounds Bounds, double Zoom)? view;

	/// <summary>
	/// The box whose points are drawn, or <see langword="null"/> when none are.
	/// </summary>
	private MapBounds? loadedBox;

	/// <summary>
	/// Counts the reads, so that a late answer is recognised.
	/// </summary>
	private int sequence;

	/// <summary>
	/// The last known value of the switch for the parking spaces.
	/// </summary>
	private bool isOn;

	/// <summary>
	/// Whether the app is off screen.
	/// </summary>
	private bool inBackground;

	/// <summary>
	/// Whether the view model was disposed.
	/// </summary>
	private bool disposed;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpacesLayerViewModel"/> class.
	/// </summary>
	/// <param name="sender">Sends the read to its handler.</param>
	/// <param name="config">The client configuration, which says whether the server offers the feature.</param>
	/// <param name="layers">The map layers, whose switch for the parking spaces this layer follows.</param>
	/// <param name="network">The status of the network.</param>
	/// <param name="resetNotice">Says when the account data was reset.</param>
	/// <param name="clock">The clock of the timers.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public OccupiedSpacesLayerViewModel(ISender sender, IClientConfigProvider config, MapLayersViewModel layers, INetworkStatus network, AccountDataResetNotice resetNotice, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(layers);
		ArgumentNullException.ThrowIfNull(network);
		ArgumentNullException.ThrowIfNull(resetNotice);
		ArgumentNullException.ThrowIfNull(clock);
		this.sender = sender;
		this.config = config;
		this.layers = layers;
		this.network = network;
		this.resetNotice = resetNotice;
		this.clock = clock;
		stopped = lifetime.Token;
		isOn = layers.Switches.Spaces;
		config.Changed += OnConfigChanged;
		layers.Changed += OnLayersChanged;
		resetNotice.DataReset += OnReset;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the server offers the feature, so that the legend explains the red points.
	/// </summary>
	public bool IsOffered => config.Current.OccupiedSpaces;

	/// <summary>
	/// Gets why no red points are drawn when the last read failed, or an empty text.
	/// </summary>
	public string StatusText { get; private set; } = string.Empty;
	#endregion

	#region Events
	/// <summary>
	/// Occurs when the points of the layer changed; it is raised with an empty list to remove them, and can be raised from any thread.
	/// </summary>
	public event EventHandler<MapLayerUpdateEventArgs>? LayerUpdated;
	#endregion

	#region Public Methods
	/// <summary>
	/// Follows the map. A move that stays inside the box that was read waits for the next regular read.
	/// </summary>
	/// <param name="bounds">What the map shows.</param>
	/// <param name="zoom">The zoom of the map.</param>
	/// <exception cref="ArgumentNullException"><paramref name="bounds"/> is <see langword="null"/>.</exception>
	public void HandleViewChanged(MapBounds bounds, double zoom)
	{
		ArgumentNullException.ThrowIfNull(bounds);
		lock (gate)
		{
			view = (bounds, zoom);
			if (disposed || inBackground || !isOn || !IsOffered || (zoom >= LayerRules.SpacesMinZoom && IsInside(loadedBox, bounds)))
			{
				return;
			}

			// A read that still runs is of the previous view; its answer would replace this short wait by the regular one.
			sequence++;
			Schedule(LayerRules.Debounce);
		}
	}

	/// <summary>
	/// Stops reading while the app is off screen.
	/// </summary>
	public void PauseForBackground()
	{
		lock (gate)
		{
			inBackground = true;
			sequence++;
			next?.Dispose();
			next = null;
		}
	}

	/// <summary>
	/// Reads again when the app is back on screen, because the points on it can be old.
	/// </summary>
	/// <returns>A task that completes when the points are drawn or removed.</returns>
	public Task ResumeFromBackgroundAsync()
	{
		lock (gate)
		{
			inBackground = false;
		}

		return RefreshAsync();
	}

	/// <summary>
	/// Reads the occupied spaces of what the map shows and draws them, or removes them when they may not be drawn.
	/// </summary>
	/// <returns>A task that completes when the points are drawn or removed.</returns>
	public async Task RefreshAsync()
	{
		var (mine, wanted) = BeginRead();
		if (wanted is not { } box)
		{
			Show(mine, null, [], string.Empty);
			return;
		}

		var read = await sender.Send(new ReadOccupiedSpacesQuery(box.South, box.West, box.North, box.East), stopped).ConfigureAwait(false);
		if (read.IsFailure)
		{
			Show(mine, null, [], ResourceText.Format(OccupiedSpaceTexts.StatusFailed, MapFailureTexts.Reason(read.Error.Code)));
			return;
		}

		Show(mine, box, read.Value, string.Empty);
	}
	#endregion

	#region IDisposable Implementation
	/// <summary>
	/// Stops the timer and the running read, and draws nothing afterwards.
	/// </summary>
	public void Dispose()
	{
		config.Changed -= OnConfigChanged;
		layers.Changed -= OnLayersChanged;
		resetNotice.DataReset -= OnReset;
		lock (gate)
		{
			if (disposed)
			{
				return;
			}

			disposed = true;
			sequence++;
			next?.Dispose();
		}

		lifetime.Cancel();
		lifetime.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts a read: earlier answers no longer count, and the box to read is chosen.
	/// </summary>
	/// <returns>The number of the read, and the box or <see langword="null"/> when no points may be drawn.</returns>
	private (int Sequence, MapBounds? Box) BeginRead()
	{
		lock (gate)
		{
			next?.Dispose();
			next = null;
			var mine = ++sequence;
			var mayDraw = !disposed && !inBackground && isOn && IsOffered && network.IsOnline;
			return (mine, mayDraw && view is { } shown && shown.Zoom >= LayerRules.SpacesMinZoom ? shown.Bounds.Pad(LoadPadding) : null);
		}
	}

	/// <summary>
	/// Draws the points of a read and plans the next one, unless a later read overtook it.
	/// </summary>
	/// <param name="mine">The number of the read.</param>
	/// <param name="box">The box that was read, or <see langword="null"/> when nothing was.</param>
	/// <param name="spaces">The occupied spaces.</param>
	/// <param name="status">Why nothing is drawn, or an empty text.</param>
	private void Show(int mine, MapBounds? box, IReadOnlyList<GeoPoint> spaces, string status)
	{
		lock (gate)
		{
			if (disposed || mine != sequence)
			{
				return;
			}

			loadedBox = box;
			StatusText = status;
			LayerUpdated?.Invoke(this, new MapLayerUpdateEventArgs(LayerName, [], MapLayerDrawings.OccupiedSpaces(spaces)));
			if (isOn && IsOffered && !inBackground)
			{
				Schedule(RefreshInterval);
			}
		}

		NotifyChanged();
	}

	/// <summary>
	/// Plans the next read; the caller holds <see cref="gate"/>.
	/// </summary>
	/// <param name="wait">The time until the read.</param>
	private void Schedule(TimeSpan wait)
	{
		next?.Dispose();
		next = clock.CreateTimer(_ => StartRefresh(), null, wait, Timeout.InfiniteTimeSpan);
	}

	/// <summary>
	/// Tells whether a view lies inside a box.
	/// </summary>
	/// <param name="box">The box, or <see langword="null"/> for none.</param>
	/// <param name="bounds">The view.</param>
	/// <returns><see langword="true"/> when the whole view lies inside the box.</returns>
	private static bool IsInside(MapBounds? box, MapBounds bounds)
	{
		return box is not null && bounds.South >= box.South && bounds.North <= box.North && bounds.West >= box.West && bounds.East <= box.East;
	}

	/// <summary>
	/// Starts a read that nobody awaits.
	/// </summary>
	private void StartRefresh() => _ = ObserveRefreshAsync();

	/// <summary>
	/// Reads and keeps a failure from faulting unobserved: the points are removed and the next read is planned.
	/// </summary>
	/// <returns>A task that never faults.</returns>
	private async Task ObserveRefreshAsync()
	{
		try
		{
			await RefreshAsync().ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The view model was disposed while the read ran.
		}
#pragma warning disable CA1031 // A refresh that nobody awaits must not fault unobserved.
		catch (Exception)
#pragma warning restore CA1031
		{
			int current;
			lock (gate)
			{
				current = sequence;
			}

			Show(current, null, [], ResourceText.Format(OccupiedSpaceTexts.StatusFailed, MapFailureTexts.Reason(string.Empty)));
		}
	}

	/// <summary>
	/// Follows the client configuration: the points appear or disappear when the server switches the feature.
	/// </summary>
	/// <param name="sender">The provider.</param>
	/// <param name="e">No data.</param>
	private void OnConfigChanged(object? sender, EventArgs e) => StartRefresh();

	/// <summary>
	/// Follows the switch of the parking spaces; the other changes of the map layers are ignored.
	/// </summary>
	/// <param name="sender">The map layers.</param>
	/// <param name="e">No data.</param>
	private void OnLayersChanged(object? sender, EventArgs e)
	{
		lock (gate)
		{
			if (isOn == layers.Switches.Spaces)
			{
				return;
			}

			isOn = layers.Switches.Spaces;
		}

		StartRefresh();
	}

	/// <summary>
	/// Removes the points at once when the account changed, because only a signed-in user may see them, and reads again.
	/// </summary>
	/// <param name="sender">The notice.</param>
	/// <param name="e">No data.</param>
	private void OnReset(object? sender, EventArgs e)
	{
		int mine;
		lock (gate)
		{
			mine = ++sequence;
		}

		Show(mine, null, [], string.Empty);
		StartRefresh();
	}
	#endregion
}
