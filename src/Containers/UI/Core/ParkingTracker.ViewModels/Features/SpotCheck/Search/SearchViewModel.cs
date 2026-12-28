using ParkingTracker.Application.Features.AddressSearch.Queries.SearchAddress;
using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.SpotCheck.Search;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The search bar: sends the typed text to the Application when it is submitted (the Nominatim usage policy
///              forbids search-as-you-type), and, from three typed characters, asks the suggestion service after a pause of
///              300 ms and opens the list with what it returns (ADR-0041); a failed suggestion says nothing. One match is
///              shown on the map with a pin and a spot check; several open a list to choose from, which closes when a match
///              is picked, when the text changes or when the map is tapped. "Not found" and a failed search are told to the
///              user in the toast. A submitted search that the user has moved on from (a new text, a pick, another search,
///              another place on the map) is cancelled, and an answer that still arrives is dropped.
/// </summary>
public sealed class SearchViewModel : ViewModelBase, IDisposable
{
	#region Fields
	/// <summary>
	/// Sends the search to the Application.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The screen that shows the result.
	/// </summary>
	private readonly SpotCheckViewModel spot;

	/// <summary>
	/// Shows the messages of the search.
	/// </summary>
	private readonly ToastViewModel toast;

	/// <summary>
	/// Suggests addresses while the user types.
	/// </summary>
	private readonly AddressSuggester suggester;

	/// <summary>
	/// Keeps an answer from being shown while the user's next action supersedes its search.
	/// </summary>
	private readonly Lock searchGate = new();

	/// <summary>
	/// The submitted search whose answer is still wanted, or <see langword="null"/>; guarded by <see cref="searchGate"/>.
	/// </summary>
	private CancellationTokenSource? runningSearch;

	/// <summary>
	/// The text in the search box.
	/// </summary>
	private string text = string.Empty;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SearchViewModel"/> class.
	/// </summary>
	/// <param name="sender">Sends the search to the Application.</param>
	/// <param name="spot">The screen that shows the result.</param>
	/// <param name="toast">Shows the messages of the search.</param>
	/// <param name="clock">Times the pause before the suggestions are asked.</param>
	public SearchViewModel(ISender sender, SpotCheckViewModel spot, ToastViewModel toast, TimeProvider clock)
	{
		this.sender = sender;
		this.spot = spot;
		this.toast = toast;
		suggester = new AddressSuggester(sender, clock, ShowSuggestions);
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the text in the search box.
	/// </summary>
	public string Text
	{
		get
		{
			return text;
		}

		set
		{
			if (string.Equals(text, value, StringComparison.Ordinal))
			{
				return;
			}

			text = value;

			// The suggester first: an answer of the old text delivered before this point is closed again just below.
			suggester.TextChanged(value);
			CloseList();
		}
	}

	/// <summary>
	/// Gets the matches of the last search that the list offers; empty while the list is closed.
	/// </summary>
	public IReadOnlyList<AddressMatch> Matches { get; private set; } = [];

	/// <summary>
	/// Gets a value indicating whether the list of matches is open.
	/// </summary>
	public bool IsListOpen { get; private set; }
	#endregion

	#region Public Methods
	/// <summary>
	/// Handles the submit of the search box. The answer is dropped when the user moved on, or the pin moved, before it came.
	/// </summary>
	/// <param name="cancellationToken">Cancels the search.</param>
	/// <returns>A task that completes when the result was shown, the user was told or the answer was dropped.</returns>
	public async Task SubmitAsync(CancellationToken cancellationToken = default)
	{
		var typed = Text.Trim();
		if (typed.Length == 0)
		{
			return;
		}

		suggester.Cancel();
		CloseList();
		var pinAtStart = spot.Pin;
		using var search = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		lock (searchGate)
		{
			runningSearch = search;
		}

		try
		{
			var result = await sender.Send(new SearchAddressQuery(typed), search.Token).ConfigureAwait(false);
			await DeliverAsync(search, pinAtStart, result).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (search.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			// The user moved on, which cancelled the request: there is nothing to show and nothing to tell.
		}
		finally
		{
			_ = TryFinish(search);
		}
	}

	/// <summary>
	/// Handles the pick of a match in the list: closes the list and shows the match on the map.
	/// </summary>
	/// <param name="match">The match the user picked.</param>
	/// <returns>A task that completes when the match was shown.</returns>
	public Task PickAsync(AddressMatch match)
	{
		suggester.Cancel();
		CloseList();
		return spot.ShowSearchResultAsync(match.Point);
	}

	/// <summary>
	/// Closes the list of matches and drops a submitted search that has not answered yet, for example on the back button, a tap on the map
	/// or a change of the text.
	/// </summary>
	public void CloseList()
	{
		SupersedeSearch();
		if (!IsListOpen)
		{
			return;
		}

		IsListOpen = false;
		Matches = [];
		NotifyChanged();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		SupersedeSearch();
		suggester.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Shows the answer of a search, unless the user moved on. The check and the start of the showing are one step under the gate, so an
	/// action of the user comes either before (the answer is dropped) or after it (the action has the last word).
	/// </summary>
	/// <param name="search">The search that was answered.</param>
	/// <param name="pinAtStart">Where the pin was when the search was submitted; a pin that moved since means the user chose another place.</param>
	/// <param name="result">The answer.</param>
	/// <returns>A task that completes when the answer was shown or dropped.</returns>
	private Task DeliverAsync(CancellationTokenSource search, GeoPoint? pinAtStart, Result<SearchAddressResponse> result)
	{
		lock (searchGate)
		{
			return TryFinish(search) && spot.Pin == pinAtStart ? ShowAnswerAsync(result) : Task.CompletedTask;
		}
	}

	/// <summary>
	/// Shows one match on the map, opens the list for several, and tells the user when there is none or the search failed.
	/// </summary>
	/// <param name="result">The answer of the search.</param>
	/// <returns>A task that completes when the answer was shown.</returns>
	private Task ShowAnswerAsync(Result<SearchAddressResponse> result)
	{
		if (result.IsFailure)
		{
			toast.Show(SpotCheckTexts.SearchFailed);
			return Task.CompletedTask;
		}

		var matches = result.Value.Matches;
		if (matches.Count == 0)
		{
			toast.Show(SpotCheckTexts.AddressNotFound);
			return Task.CompletedTask;
		}

		if (matches.Count == 1)
		{
			return spot.ShowSearchResultAsync(matches[0].Point);
		}

		Matches = matches;
		IsListOpen = true;
		NotifyChanged();
		return Task.CompletedTask;
	}

	/// <summary>
	/// Marks a search as answered when it is still the one the user waits for.
	/// </summary>
	/// <param name="search">The search.</param>
	/// <returns><see langword="false"/> when the user moved on or the search was finished before.</returns>
	private bool TryFinish(CancellationTokenSource search)
	{
		lock (searchGate)
		{
			if (!ReferenceEquals(runningSearch, search))
			{
				return false;
			}

			runningSearch = null;
			return true;
		}
	}

	/// <summary>
	/// Drops the running search and cancels its request.
	/// </summary>
	private void SupersedeSearch()
	{
		// Cancelled under the gate, because the search disposes its source once it has passed the gate itself.
		lock (searchGate)
		{
			var superseded = runningSearch;
			runningSearch = null;
			superseded?.Cancel();
		}
	}

	/// <summary>
	/// Opens the list with the suggestions of the typed text.
	/// </summary>
	/// <param name="suggestions">The suggestions, at least one.</param>
	private void ShowSuggestions(IReadOnlyList<AddressMatch> suggestions)
	{
		Matches = suggestions;
		IsListOpen = true;
		NotifyChanged();
	}
	#endregion
}
