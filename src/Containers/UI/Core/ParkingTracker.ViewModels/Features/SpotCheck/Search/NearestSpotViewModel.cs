using System.Globalization;
using ParkingTracker.Application.Features.Availability.Queries.ReadAvailableSegments;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Errors;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Navigation;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Tracking;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.SpotCheck.Search;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The nearest-spot block of the bottom sheet: searches the nearest spots the card covers, keeps the answer of the
///              latest search only, and opens the best one in Waze or Google Maps through the link launcher.
/// </summary>
public sealed class NearestSpotViewModel : ViewModelBase
{
	#region Constants
	/// <summary>
	/// The walking speed used for the estimate, in metres per minute.
	/// </summary>
	private const double WalkingMetresPerMinute = 80;

	/// <summary>
	/// How many spots the search is asked for, so that spots on available segments can move to the front; only <see cref="ShownCount"/> are shown.
	/// </summary>
	private const int CandidateCount = 12;

	/// <summary>
	/// How many spots are shown: the best one and two others.
	/// </summary>
	private const int ShownCount = 3;
	#endregion

	#region Fields
	/// <summary>
	/// Sends the search to the Application.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// Opens the navigation links.
	/// </summary>
	private readonly ILinkLauncher launcher;

	/// <summary>
	/// Clock that stamps the searches.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Counts the searches, so that an older answer cannot replace a newer one.
	/// </summary>
	private int sequence;

	/// <summary>
	/// The last search that started.
	/// </summary>
	private SpotSearch? lastSearch;

	/// <summary>
	/// The keys of the segments listed as available around the last search; empty when the read failed, the feature is off or none is listed.
	/// </summary>
	private IReadOnlySet<string> availableSegments = new HashSet<string>(StringComparer.Ordinal);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="NearestSpotViewModel"/> class.
	/// </summary>
	/// <param name="sender">Sends the search to the Application.</param>
	/// <param name="launcher">Opens the navigation links.</param>
	/// <param name="clock">Clock that stamps the searches.</param>
	public NearestSpotViewModel(ISender sender, ILinkLauncher launcher, TimeProvider clock)
	{
		this.sender = sender;
		this.launcher = launcher;
		this.clock = clock;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets what the block shows.
	/// </summary>
	public NearestSpotState State { get; private set; }

	/// <summary>
	/// Gets the best spot, or <see langword="null"/> unless <see cref="State"/> is <see cref="NearestSpotState.Found"/>.
	/// </summary>
	public FreeSpot? Best { get; private set; }

	/// <summary>
	/// Gets the other spots found, nearest first.
	/// </summary>
	public IReadOnlyList<FreeSpot> Others { get; private set; } = [];

	/// <summary>
	/// Gets why the search failed, when <see cref="State"/> is <see cref="NearestSpotState.Failed"/>.
	/// </summary>
	public string FailureMessage { get; private set; } = string.Empty;

	/// <summary>
	/// Gets the note that a spot was freed recently on the street of the best spot, or an empty text. It is a hint from other drivers and
	/// never changes the verdict of a spot check.
	/// </summary>
	public string AvailabilityNote => Best?.Segment is { } key && availableSegments.Contains(key) ? AvailabilityTexts.PopupText : string.Empty;

	/// <summary>
	/// Gets the line under the best spot: that the card covers it, how far it is and how long the walk takes.
	/// </summary>
	public string BestSubtitle => Best is null
		? string.Empty
		: ResourceText.Format(SpotCheckTexts.NearbyBestSubtitle, Round(Best.Metres), WalkMinutes(Best.Metres));

	/// <summary>
	/// Gets the line that lists the other spots, or an empty text when there are none.
	/// </summary>
	public string OthersText => Others.Count == 0
		? string.Empty
		: ResourceText.Format(SpotCheckTexts.NearbyOthers, string.Join(" · ", Others.Select(spot => ResourceText.Format(SpotCheckTexts.NearbyOtherItem, spot.Label, Round(spot.Metres)))));
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether a new search is due for a place just checked.
	/// </summary>
	/// <param name="at">The place that was just checked.</param>
	/// <param name="source">Whether the place is the user's position or a pin.</param>
	/// <returns><see langword="true"/> when the search should run, by <see cref="TrackingRules.IsSpotSearchDue"/>.</returns>
	public bool IsSearchDue(GeoPoint at, CheckSource source)
	{
		return TrackingRules.IsSpotSearchDue(lastSearch, at, clock.GetUtcNow(), source);
	}

	/// <summary>
	/// Searches the nearest spots the card covers around a place and shows them; the spots and the failure of the previous search are forgotten at once.
	/// </summary>
	/// <param name="from">The place to search around.</param>
	/// <param name="cancellationToken">Cancels the search.</param>
	/// <returns>The best spot; <see langword="null"/> when nothing was found, the search failed, or a newer search replaced this one.</returns>
	public async Task<FreeSpot?> ShowAsync(GeoPoint from, CancellationToken cancellationToken = default)
	{
		var mine = ++sequence;
		lastSearch = new SpotSearch(from, clock.GetUtcNow());
		State = NearestSpotState.Loading;
		Best = null;
		Others = [];
		FailureMessage = string.Empty;
		NotifyChanged();
		var search = sender.Send(new FindFreeSpotsQuery(from.Latitude, from.Longitude, CandidateCount), cancellationToken);
		var available = ReadAvailableSegmentsAsync(from, cancellationToken);
		var result = await search.ConfigureAwait(false);
		var keys = await available.ConfigureAwait(false);
		if (mine != sequence)
		{
			return null;
		}

		if (result.IsFailure)
		{
			State = NearestSpotState.Failed;
			FailureMessage = ResourceText.Format(SpotCheckTexts.NearbySearchFailed, FailureReason(result.Error));
		}
		else
		{
			availableSegments = keys;
			IReadOnlyList<FreeSpot> shown = [.. SpotRanking.AvailableFirst(result.Value, keys).Take(ShownCount)];
			Apply(shown);
		}

		NotifyChanged();
		return Best;
	}

	/// <summary>
	/// Hides the block, drops the answer of a search that is still running and forgets the spots and the failure of the last one.
	/// </summary>
	public void Hide()
	{
		sequence++;
		State = NearestSpotState.Hidden;
		Best = null;
		Others = [];
		FailureMessage = string.Empty;
		NotifyChanged();
	}

	/// <summary>
	/// Opens the best spot in Waze.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	public Task OpenWazeAsync(CancellationToken cancellationToken = default)
	{
		return Best is null ? Task.CompletedTask : launcher.OpenAsync(NavigationLinks.Waze(Best.Point), cancellationToken);
	}

	/// <summary>
	/// Opens the best spot in Google Maps with driving directions.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	public Task OpenGoogleMapsAsync(CancellationToken cancellationToken = default)
	{
		return Best is null ? Task.CompletedTask : launcher.OpenAsync(NavigationLinks.GoogleMapsDriving(Best.Point), cancellationToken);
	}

	/// <summary>
	/// Opens the best spot in the navigation application the user chose.
	/// </summary>
	/// <param name="app">The application to open.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	public Task OpenAsync(NavigationApp app, CancellationToken cancellationToken = default)
	{
		return app == NavigationApp.GoogleMaps ? OpenGoogleMapsAsync(cancellationToken) : OpenWazeAsync(cancellationToken);
	}

	/// <summary>
	/// Rounds a distance to whole metres the way the free-spot sheet does, so that the Places tab shows the same figure.
	/// </summary>
	/// <param name="metres">The distance.</param>
	/// <returns>The whole number of metres.</returns>
	public static double Round(double metres) => Math.Round(metres, MidpointRounding.AwayFromZero);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads which segments around the search are listed as available. A failed or disabled read gives none, which leaves the order of the
	/// search as it is.
	/// </summary>
	/// <param name="from">Where the search starts.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the keys of the available segments, empty when there are none or the read failed.</returns>
	private async Task<IReadOnlySet<string>> ReadAvailableSegmentsAsync(GeoPoint from, CancellationToken cancellationToken)
	{
		var box = GeoBox.Around(from, AreaDecider.SearchDelta);
		var read = await sender.Send(new ReadAvailableSegmentsQuery(box.South, box.West, box.North, box.East), cancellationToken).ConfigureAwait(false);
		return read is { IsSuccess: true } ? read.Value.Keys : new HashSet<string>(StringComparer.Ordinal);
	}

	/// <summary>
	/// Takes the spots of a finished search.
	/// </summary>
	/// <param name="spots">The spots, nearest first.</param>
	private void Apply(IReadOnlyList<FreeSpot> spots)
	{
		if (spots.Count == 0)
		{
			State = NearestSpotState.NoneFound;
			return;
		}

		State = NearestSpotState.Found;
		Best = spots[0];
		Others = [.. spots.Skip(1)];
	}

	/// <summary>
	/// Estimates the walk to a spot, at least one minute.
	/// </summary>
	/// <param name="metres">The distance.</param>
	/// <returns>The minutes.</returns>
	private static double WalkMinutes(double metres) => Math.Max(1, Round(metres / WalkingMetresPerMinute));

	/// <summary>
	/// Gets the reason of a failed search in the language of the phone: the sentence of the search itself when the card or the lists cannot be used, otherwise the reason that the error code stands for, never the message of a source.
	/// </summary>
	/// <param name="error">The error of the search.</param>
	/// <returns>The text to show.</returns>
	private static string FailureReason(Error error)
	{
		return string.Equals(error.Code, SpotSearchErrors.UnavailableCode, StringComparison.Ordinal) ? error.Message : MapFailureTexts.Reason(error.Code);
	}
	#endregion
}
