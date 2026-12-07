using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.AddressSearch.Queries.SearchAddress;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.SavedPlaces.Errors;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.Places;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The map mode that sets Home, Work or a favourite place, like the place pickers of Waze and Google Maps
///              (ADR-0030). The user searches an address (one match goes straight to the map, several are listed), uses the
///              position, or taps the map; the chosen place gets a pin that can be dragged, and only a tap on Save writes it,
///              so nothing is ever saved before the user confirms. While it is open the map is not moved to the position of
///              the user, whether the position is followed or not; the following state is kept and works again when the
///              picker closes. A place outside the Brussels box cannot be saved; the domain still validates, and its refusal
///              is told in the toast. A place on a building, off the street, cannot be saved either: after every choice the picker asks
///              the Application whether the point is on a street with parking rules and asks the user to move the pin when it is not;
///              a check that fails, or no network, does not block saving. A favourite also has a name, which the user can change, and which is required; a new
///              favourite is offered the name of the match. From three typed characters it also suggests addresses after a
///              pause of 300 ms and lists them like the matches of a search (ADR-0041); a failed suggestion says nothing. A
///              saved place, or a favourite chosen from the list, is opened with its pin, so that it can be moved, renamed or
///              removed. Every failure is told in the toast and never thrown to the screen.
/// </summary>
public sealed partial class PlacePickerViewModel : ViewModelBase, IDisposable
{
	#region Constants
	/// <summary>
	/// The hint under the label of the chosen place.
	/// </summary>
	public const string DragHint = "Drag the pin to adjust";

	/// <summary>
	/// The label of a place the user chose by moving the pin or tapping the map; finding the address of a point is not done.
	/// </summary>
	public const string MovedLabel = "Pin moved on the map";

	/// <summary>
	/// The label of the position of the user.
	/// </summary>
	public const string MyPositionLabel = "My position";

	/// <summary>
	/// The label of a saved place that has no address in words.
	/// </summary>
	public const string SavedPositionLabel = "Saved from the map";

	/// <summary>
	/// What the user is told when the database refused to save or remove a place.
	/// </summary>
	public const string WriteFailedText = "Your places could not be saved. Please try again.";

	/// <summary>
	/// The most characters the name of a favourite may have.
	/// </summary>
	public const int MaxNameLength = SavedPlace.MaximumLabelLength;
	#endregion

	#region Fields
	/// <summary>
	/// Port to the saved places.
	/// </summary>
	private readonly IPlacesStore store;

	/// <summary>
	/// Sends the address search to the Application.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The screen that knows the position on screen.
	/// </summary>
	private readonly SpotCheckViewModel spot;

	/// <summary>
	/// The saved places, which are read again after a change.
	/// </summary>
	private readonly PlacesViewModel places;

	/// <summary>
	/// Shows the messages of the picker.
	/// </summary>
	private readonly ToastViewModel toast;

	/// <summary>
	/// Suggests addresses while the user types.
	/// </summary>
	private readonly AddressSuggester suggester;

	/// <summary>
	/// Logs the street checks that failed.
	/// </summary>
	private readonly ILogger<PlacePickerViewModel> logger;

	/// <summary>
	/// Guards <see cref="streetCheck"/> and the street flags, because the answer of a check arrives on a pool thread while the pin
	/// moves on the UI thread.
	/// </summary>
	private readonly Lock streetGate = new();

	/// <summary>
	/// Cancels the street check of the previous pin when the pin moves again; <see langword="null"/> while no check runs.
	/// </summary>
	private CancellationTokenSource? streetCheck;

	/// <summary>
	/// The street check that was started last, which a test can await.
	/// </summary>
	private Task streetCheckTask = Task.CompletedTask;

	/// <summary>
	/// The address in words that is saved with the chosen place; <see langword="null"/> when the place was chosen on the map.
	/// </summary>
	private string? candidateAddress;

	/// <summary>
	/// The text in the search box.
	/// </summary>
	private string searchText = string.Empty;

	/// <summary>
	/// The name of the favourite being set.
	/// </summary>
	private string favouriteName = string.Empty;

	/// <summary>
	/// Whether the name was filled by the picker from a match, so that a later match may replace it; a name the user typed is kept.
	/// </summary>
	private bool nameIsSuggested = true;

	/// <summary>
	/// The favourite being changed; <see langword="null"/> when a new place is set.
	/// </summary>
	private SavedPlaceId? editedFavourite;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PlacePickerViewModel"/> class.
	/// </summary>
	/// <param name="store">Port to the saved places.</param>
	/// <param name="sender">Sends the address search to the Application.</param>
	/// <param name="spot">The screen that knows the position on screen.</param>
	/// <param name="places">The saved places, which are read again after a change.</param>
	/// <param name="toast">Shows the messages of the picker.</param>
	/// <param name="clock">Times the pause before the suggestions are asked.</param>
	/// <param name="logger">Logs the street checks that failed.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public PlacePickerViewModel(IPlacesStore store, ISender sender, SpotCheckViewModel spot, PlacesViewModel places, ToastViewModel toast, TimeProvider clock, ILogger<PlacePickerViewModel> logger)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(spot);
		ArgumentNullException.ThrowIfNull(places);
		ArgumentNullException.ThrowIfNull(toast);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.store = store;
		this.sender = sender;
		this.spot = spot;
		this.places = places;
		this.toast = toast;
		this.logger = logger;
		suggester = new AddressSuggester(sender, clock, ShowSuggestions);
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the step the picker is in.
	/// </summary>
	public PlacePickerState State { get; private set; } = PlacePickerState.Idle;

	/// <summary>
	/// Gets a value indicating whether the picker is open, so that the map is in picker mode.
	/// </summary>
	public bool IsActive => State != PlacePickerState.Idle;

	/// <summary>
	/// Gets the kind of place being set.
	/// </summary>
	public PlaceKind Kind { get; private set; } = PlaceKind.Home;

	/// <summary>
	/// Gets the title of the picker header.
	/// </summary>
	public string Title => Kind switch
	{
		PlaceKind.Home => "Set home",
		PlaceKind.Work => "Set work",
		PlaceKind.Favourite => editedFavourite is null ? "Add a favourite" : "Edit favourite",
		_ => throw new InvalidOperationException("The picker has no title for this kind of place."),
	};

	/// <summary>
	/// Gets a value indicating whether a favourite is being set, which has a name.
	/// </summary>
	public bool IsFavourite => Kind == PlaceKind.Favourite;

	/// <summary>
	/// Gets or sets the name of the favourite being set; typing it replaces the name that was offered.
	/// </summary>
	public string FavouriteName
	{
		get
		{
			return favouriteName;
		}

		set
		{
			var typed = value ?? string.Empty;
			if (string.Equals(favouriteName, typed, StringComparison.Ordinal))
			{
				return;
			}

			favouriteName = typed;
			nameIsSuggested = false;
			NotifyChanged();
		}
	}

	/// <summary>
	/// Gets or sets the text in the search box; a change closes the list of matches.
	/// </summary>
	public string SearchText
	{
		get
		{
			return searchText;
		}

		set
		{
			if (string.Equals(searchText, value, StringComparison.Ordinal))
			{
				return;
			}

			searchText = value;

			// The suggester first: an answer of the old text delivered before this point is closed again just below.
			suggester.TextChanged(value);
			CloseResults();
		}
	}

	/// <summary>
	/// Gets the matches the list offers; empty while the list is closed.
	/// </summary>
	public IReadOnlyList<AddressMatch> Matches { get; private set; } = [];

	/// <summary>
	/// Gets the place the pin is on, or <see langword="null"/> while no place is chosen.
	/// </summary>
	public GeoPoint? Candidate { get; private set; }

	/// <summary>
	/// Gets the words that name the chosen place.
	/// </summary>
	public string CandidateLabel { get; private set; } = string.Empty;

	/// <summary>
	/// Gets a value indicating whether a search is running.
	/// </summary>
	public bool IsBusy { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the confirm bar is shown: a place is chosen or being saved.
	/// </summary>
	public bool IsConfirmShown => State is PlacePickerState.Confirming or PlacePickerState.Saving;

	/// <summary>
	/// Gets a value indicating whether the chosen place lies outside the Brussels box, where it cannot be saved.
	/// </summary>
	public bool IsOutsideBrussels => Candidate is { } point && !IsInsideBrussels(point);

	/// <summary>
	/// Gets a value indicating whether the street under the pin is being checked, which holds Save back for a moment.
	/// </summary>
	public bool IsCheckingStreet { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the pin is not on a street with parking rules, for example on a building, where it cannot be saved.
	/// </summary>
	public bool IsOffStreet { get; private set; }

	/// <summary>
	/// Gets the status shown while the street under the pin is checked.
	/// </summary>
	public static string CheckingStreetText => PlacesTexts.CheckingStreet;

	/// <summary>
	/// Gets the alert shown when the pin is not on a street.
	/// </summary>
	public static string OffStreetText => PlacesTexts.OffStreetPin;

	/// <summary>
	/// Gets the street check that was started last; completes at once when none runs. For the tests, which await the check.
	/// </summary>
	internal Task PendingStreetCheck => streetCheckTask;

	/// <summary>
	/// Gets a value indicating whether Save is enabled: a place is chosen, inside Brussels and on a street, a favourite has a name, and nothing is being written.
	/// </summary>
	public bool CanSave => State == PlacePickerState.Confirming && Candidate is not null && !IsOutsideBrussels && !IsCheckingStreet && !IsOffStreet && (!IsFavourite || HasName);

	/// <summary>
	/// Gets a value indicating whether the favourite has a name that is not blank.
	/// </summary>
	public bool HasName => !string.IsNullOrWhiteSpace(favouriteName);

	/// <summary>
	/// Gets a value indicating whether the place being set is saved already, so that it can be removed.
	/// </summary>
	public bool HasSavedPlace => IsFavourite ? editedFavourite is not null : places.PlaceOf(Kind) is not null;
	#endregion

	#region Public Methods
	/// <summary>
	/// Opens the picker for a kind of place. A home or work place that is already saved is shown with its pin, so that it can be moved
	/// or removed; the favourite kind always starts a new favourite.
	/// </summary>
	/// <param name="kind">Home, work or favourite.</param>
	public void Start(PlaceKind kind)
	{
		if (State == PlacePickerState.Saving)
		{
			return;
		}

		Begin(kind, null);
		if (places.PlaceOf(kind) is { } saved)
		{
			Choose(saved.Point, string.IsNullOrEmpty(saved.AddressText) ? SavedPositionLabel : saved.AddressText, saved.AddressText, null);
			return;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Opens the picker on a saved favourite, with its pin and its name, so that it can be renamed, moved or removed.
	/// </summary>
	/// <param name="favourite">The favourite to change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="favourite"/> is <see langword="null"/>.</exception>
	public void Edit(PlaceShortcut favourite)
	{
		ArgumentNullException.ThrowIfNull(favourite);
		if (State == PlacePickerState.Saving)
		{
			return;
		}

		Begin(PlaceKind.Favourite, favourite.Id);
		favouriteName = favourite.Label;
		nameIsSuggested = false;
		Choose(favourite.Point, string.IsNullOrEmpty(favourite.AddressText) ? SavedPositionLabel : favourite.AddressText, favourite.AddressText, null);
	}

	/// <summary>
	/// Searches the typed address: one match is chosen at once, several are listed to choose from.
	/// </summary>
	/// <param name="cancellationToken">Cancels the search.</param>
	/// <returns>A task that completes when the result was shown or the user was told why not.</returns>
	public async Task SearchAsync(CancellationToken cancellationToken = default)
	{
		var typed = SearchText.Trim();
		if (typed.Length == 0 || IsBusy || !IsActive || State == PlacePickerState.Saving)
		{
			return;
		}

		suggester.Cancel();
		CloseResults();
		SetBusy(true);
		try
		{
			var result = await sender.Send(new SearchAddressQuery(typed), cancellationToken).ConfigureAwait(false);
			ShowSearchResult(result, typed);
		}
		finally
		{
			SetBusy(false);
		}
	}

	/// <summary>
	/// Chooses a match of the list and closes the list.
	/// </summary>
	/// <param name="match">The match the user picked.</param>
	public void Pick(AddressMatch match)
	{
		ArgumentNullException.ThrowIfNull(match);
		suggester.Cancel();
		Matches = [];
		ChooseMatch(match, SearchText.Trim());
	}

	/// <summary>
	/// Chooses the position of the user, as the map screen knows it.
	/// </summary>
	public void UseMyPosition()
	{
		if (!IsActive || State == PlacePickerState.Saving)
		{
			return;
		}

		if (spot.CurrentPosition is not { } position)
		{
			toast.Show("No position yet.");
			return;
		}

		Matches = [];
		Choose(position, MyPositionLabel, null, MyPositionLabel);
	}

	/// <summary>
	/// Moves the chosen place, because the pin was dragged or the map was tapped.
	/// </summary>
	/// <param name="point">The new place.</param>
	public void MoveCandidate(GeoPoint point)
	{
		if (!IsActive || State == PlacePickerState.Saving)
		{
			return;
		}

		Matches = [];
		Choose(point, MovedLabel, null, null);
	}

	/// <summary>
	/// Closes the list of matches and goes back to where the user was.
	/// </summary>
	public void CloseResults()
	{
		if (State != PlacePickerState.Results)
		{
			return;
		}

		Matches = [];
		State = Candidate is null ? PlacePickerState.Searching : PlacePickerState.Confirming;
		NotifyChanged();
	}

	/// <summary>
	/// Writes the chosen place, the only moment anything is saved; then the picker closes and the user is told.
	/// </summary>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the place was saved or the user was told why not.</returns>
	public async Task SaveAsync(CancellationToken cancellationToken = default)
	{
		if (!CanSave || Candidate is not { } point)
		{
			return;
		}

		var kind = Kind;
		State = PlacePickerState.Saving;
		NotifyChanged();
		try
		{
			var saved = await WriteAsync(kind, point, cancellationToken).ConfigureAwait(false);
			if (saved.IsFailure)
			{
				ReturnToConfirming(RefusalText(kind, saved.Error));
				return;
			}
		}
		catch (InvalidOperationException failure)
		{
			ReturnToConfirming(WriteFailureText(failure));
			return;
		}

		await places.LoadAsync(cancellationToken).ConfigureAwait(false);
		Leave();
		toast.Show($"{NameOf(kind)} saved.");
	}

	/// <summary>
	/// Removes the saved place of the kind being set; then the picker closes and the user is told.
	/// </summary>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the place was removed or the user was told why not.</returns>
	public async Task RemoveAsync(CancellationToken cancellationToken = default)
	{
		if (!IsActive || State == PlacePickerState.Saving)
		{
			return;
		}

		var kind = Kind;
		if (kind == PlaceKind.Favourite && editedFavourite is null)
		{
			return;
		}

		try
		{
			await DeleteAsync(kind, cancellationToken).ConfigureAwait(false);
		}
		catch (InvalidOperationException failure)
		{
			toast.Show(WriteFailureText(failure));
			return;
		}

		await places.LoadAsync(cancellationToken).ConfigureAwait(false);
		Leave();
		toast.Show($"{NameOf(kind)} removed.");
	}

	/// <summary>
	/// Leaves the picker without saving anything, for the Cancel button and the back button.
	/// </summary>
	public void Cancel()
	{
		if (!IsActive || State == PlacePickerState.Saving)
		{
			return;
		}

		Leave();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		CancelStreetCheck();
		suggester.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Lists the suggestions of the typed text like the matches of a search, unless the picker is closed or writing.
	/// </summary>
	/// <param name="suggestions">The suggestions, at least one.</param>
	private void ShowSuggestions(IReadOnlyList<AddressMatch> suggestions)
	{
		if (!IsActive || State == PlacePickerState.Saving)
		{
			return;
		}

		Matches = suggestions;
		State = PlacePickerState.Results;
		NotifyChanged();
	}

	/// <summary>
	/// Starts the picker over: nothing is chosen yet.
	/// </summary>
	/// <param name="kind">Home, work or favourite.</param>
	/// <param name="favourite">The favourite being changed, or <see langword="null"/> for a new place.</param>
	private void Begin(PlaceKind kind, SavedPlaceId? favourite)
	{
		suggester.Cancel();
		Kind = kind;
		editedFavourite = favourite;
		favouriteName = string.Empty;
		nameIsSuggested = true;

		// Following the position would pan the map back to the user and hide the pin of the place being chosen.
		spot.SuspendFollowing();
		searchText = string.Empty;
		Matches = [];
		Candidate = null;
		CandidateLabel = string.Empty;
		candidateAddress = null;
		CancelStreetCheck();
		State = PlacePickerState.Searching;
	}

	/// <summary>
	/// Tells whether a point lies inside the Brussels box, edges included.
	/// </summary>
	/// <param name="point">The point.</param>
	/// <returns><see langword="true"/> when the point is inside.</returns>
	private static bool IsInsideBrussels(GeoPoint point)
	{
		var box = SavedPlaces.BrusselsBox;
		return point.Latitude >= box.South && point.Latitude <= box.North && point.Longitude >= box.West && point.Longitude <= box.East;
	}

	/// <summary>
	/// Words why a write of the saved places failed: the message of unreadable saved data, otherwise a general text.
	/// </summary>
	/// <param name="failure">What the store threw.</param>
	/// <returns>The text for the toast.</returns>
	private static string WriteFailureText(InvalidOperationException failure)
	{
		return failure is SavedDataUnreadableException ? failure.Message : WriteFailedText;
	}

	/// <summary>
	/// Words the reason why a place was refused.
	/// </summary>
	/// <param name="kind">Home, work or favourite.</param>
	/// <param name="error">The error of the domain.</param>
	/// <returns>The text for the toast.</returns>
	private static string RefusalText(PlaceKind kind, Error error)
	{
		return string.Equals(error.Code, SavedPlacesErrors.PointOutsideBrussels.Code, StringComparison.Ordinal)
			? $"{NameOf(kind)} has to be inside the Brussels-Capital Region."
			: error.Message;
	}

	/// <summary>
	/// Builds the short address that is saved with a confirmed match: its label and locality, such as "Rue de la Gare · 1040 Etterbeek",
	/// instead of the long display name of the service.
	/// </summary>
	/// <param name="match">The match.</param>
	/// <param name="typed">What the user typed, used when the match has no name at all.</param>
	/// <returns>The label and the locality, the label alone, or the display name when the match has no label.</returns>
	private static string SavedAddressOf(AddressMatch match, string typed)
	{
		if (string.IsNullOrWhiteSpace(match.Label))
		{
			return FirstText(match.DisplayName, null, typed);
		}

		return string.IsNullOrWhiteSpace(match.Locality) ? match.Label : $"{match.Label} · {match.Locality}";
	}

	/// <summary>
	/// Gives the word the user reads for a kind of place in the toast.
	/// </summary>
	/// <param name="kind">Home, work or favourite.</param>
	/// <returns>The name of the kind.</returns>
	private static string NameOf(PlaceKind kind)
	{
		return kind switch
		{
			PlaceKind.Favourite => "Favourite",
			_ => kind.ToString(),
		};
	}

	/// <summary>
	/// Writes the chosen place to the store: Home and Work replace the saved one, a new favourite is added, an edited favourite is changed.
	/// </summary>
	/// <param name="kind">Home, work or favourite.</param>
	/// <param name="point">Where the place is.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task with success, or the refusal of the domain.</returns>
	/// <exception cref="InvalidOperationException">The database refused the change.</exception>
	private Task<Result> WriteAsync(PlaceKind kind, GeoPoint point, CancellationToken cancellationToken)
	{
		if (kind != PlaceKind.Favourite)
		{
			return store.SavePlaceAsync(kind, point, candidateAddress, cancellationToken);
		}

		return editedFavourite is { } id
			? store.UpdateFavouriteAsync(id, favouriteName, point, candidateAddress, cancellationToken)
			: store.AddFavouriteAsync(favouriteName, point, candidateAddress, cancellationToken);
	}

	/// <summary>
	/// Removes the place being set from the store.
	/// </summary>
	/// <param name="kind">Home, work or favourite.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the place is removed.</returns>
	/// <exception cref="InvalidOperationException">The database refused the change.</exception>
	private Task DeleteAsync(PlaceKind kind, CancellationToken cancellationToken)
	{
		return kind == PlaceKind.Favourite && editedFavourite is { } id
			? store.RemoveFavouriteAsync(id, cancellationToken)
			: store.ClearPlaceAsync(kind, cancellationToken);
	}

	/// <summary>
	/// Takes the first text that is not blank.
	/// </summary>
	/// <param name="first">The preferred text.</param>
	/// <param name="second">The text used when the first is blank.</param>
	/// <param name="last">The text used when both are blank.</param>
	/// <returns>The first text with content.</returns>
	private static string FirstText(string? first, string? second, string last)
	{
		if (!string.IsNullOrWhiteSpace(first))
		{
			return first;
		}

		return string.IsNullOrWhiteSpace(second) ? last : second;
	}

	/// <summary>
	/// Shows what a search found: the failure or "not found" in the toast, one match on the map, several in the list.
	/// </summary>
	/// <param name="result">The answer of the search.</param>
	/// <param name="typed">What the user typed.</param>
	private void ShowSearchResult(Result<SearchAddressResponse> result, string typed)
	{
		if (result.IsFailure)
		{
			toast.Show("Search failed — check your connection.");
			return;
		}

		var matches = result.Value.Matches;
		if (matches.Count == 0)
		{
			toast.Show("Address not found.");
		}
		else if (matches.Count == 1)
		{
			ChooseMatch(matches[0], typed);
		}
		else
		{
			Matches = matches;
			State = PlacePickerState.Results;
			NotifyChanged();
		}
	}

	/// <summary>
	/// Chooses a match: the pin goes on it and the confirm bar names it.
	/// </summary>
	/// <param name="match">The match.</param>
	/// <param name="typed">What the user typed, used when the match has no name.</param>
	private void ChooseMatch(AddressMatch match, string typed)
	{
		var label = FirstText(match.Label, match.DisplayName, typed);
		Choose(match.Point, label, SavedAddressOf(match, typed), label);
	}

	/// <summary>
	/// Puts the pin on a place and asks the user to confirm it.
	/// </summary>
	/// <param name="point">Where the place is.</param>
	/// <param name="label">The words that name it on the confirm bar.</param>
	/// <param name="address">The address in words to save with it; <see langword="null"/> when it has none.</param>
	/// <param name="suggestedName">The name to offer a new favourite; <see langword="null"/> keeps the name as it is.</param>
	private void Choose(GeoPoint point, string label, string? address, string? suggestedName)
	{
		if (suggestedName is not null && nameIsSuggested)
		{
			favouriteName = suggestedName.Length > MaxNameLength ? suggestedName[..MaxNameLength].TrimEnd() : suggestedName;
		}

		Candidate = point;
		CandidateLabel = label;
		candidateAddress = address;
		State = PlacePickerState.Confirming;
		StartStreetCheck(point);
		NotifyChanged();
	}

	/// <summary>
	/// Starts asking whether a point is on a street, and drops the check of the previous point.
	/// </summary>
	/// <param name="point">The point of the pin.</param>
	private void StartStreetCheck(GeoPoint point)
	{
		var source = new CancellationTokenSource();
		lock (streetGate)
		{
			CancelStreetCheck();
			streetCheck = source;
			IsOffStreet = false;
			IsCheckingStreet = true;
		}

		streetCheckTask = CheckStreetAsync(point, source);
	}

	/// <summary>
	/// Cancels the street check that runs, forgets its answer and clears the flags.
	/// </summary>
	private void CancelStreetCheck()
	{
		lock (streetGate)
		{
			if (streetCheck is { } running)
			{
				streetCheck = null;
				running.Cancel();
				running.Dispose();
			}

			IsCheckingStreet = false;
			IsOffStreet = false;
		}
	}

	/// <summary>
	/// Asks the Application whether a point is on a street. Only an answer "off the street" blocks saving: a failed check or no network
	/// lets the user save, so that the picker works offline.
	/// </summary>
	/// <param name="point">The point of the pin.</param>
	/// <param name="source">The check, whose token is cancelled when the pin moves again.</param>
	/// <returns>A task that completes when the answer was shown or the check was replaced.</returns>
	private async Task CheckStreetAsync(GeoPoint point, CancellationTokenSource source)
	{
		var offStreet = false;
		try
		{
			var result = await sender.Send(new DecideSpotQuery(point.Latitude, point.Longitude, null), source.Token).ConfigureAwait(false);
			if (result.IsFailure)
			{
				LogStreetCheckFailed(logger, Kind, result.Error.Code, result.Error.Message);
			}
			else
			{
				offStreet = result.Value.IsOffStreet;
			}
		}
		catch (OperationCanceledException) when (source.IsCancellationRequested)
		{
			// The pin moved again or the picker closed; the newer check, if any, tells the answer.
			return;
		}
		catch (Exception exception)
		{
			// A cancellation the picker did not ask for, such as a timeout of a source, is a failed check: it must not block saving.
			LogStreetCheckThrew(logger, exception, Kind);
		}

		lock (streetGate)
		{
			if (!ReferenceEquals(streetCheck, source))
			{
				return;
			}

			IsOffStreet = offStreet;
			IsCheckingStreet = false;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Logs a street check that came back as a failure. The place is named by its kind only, because its position is personal data.
	/// </summary>
	/// <param name="logger">The logger.</param>
	/// <param name="kind">The kind of the place.</param>
	/// <param name="code">The error code.</param>
	/// <param name="message">The error message.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The street check of a {Kind} place failed ({Code}): {Message}")]
	private static partial void LogStreetCheckFailed(ILogger logger, PlaceKind kind, string code, string message);

	/// <summary>
	/// Logs a street check that threw. The place is named by its kind only, because its position is personal data.
	/// </summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exception">What was thrown.</param>
	/// <param name="kind">The kind of the place.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The street check of a {Kind} place threw an exception")]
	private static partial void LogStreetCheckThrew(ILogger logger, Exception exception, PlaceKind kind);

	/// <summary>
	/// Goes back to the confirm bar after a save that did not work, and tells the user why.
	/// </summary>
	/// <param name="message">The text for the toast.</param>
	private void ReturnToConfirming(string message)
	{
		State = PlacePickerState.Confirming;
		NotifyChanged();
		toast.Show(message);
	}

	/// <summary>
	/// Closes the picker and forgets the chosen place.
	/// </summary>
	private void Leave()
	{
		suggester.Cancel();
		spot.ResumeFollowing();
		CancelStreetCheck();
		State = PlacePickerState.Idle;
		Candidate = null;
		CandidateLabel = string.Empty;
		candidateAddress = null;
		editedFavourite = null;
		favouriteName = string.Empty;
		nameIsSuggested = true;
		Matches = [];
		searchText = string.Empty;
		NotifyChanged();
	}

	/// <summary>
	/// Sets whether a search runs and tells the components.
	/// </summary>
	/// <param name="busy">Whether the search runs.</param>
	private void SetBusy(bool busy)
	{
		IsBusy = busy;
		NotifyChanged();
	}
	#endregion
}
