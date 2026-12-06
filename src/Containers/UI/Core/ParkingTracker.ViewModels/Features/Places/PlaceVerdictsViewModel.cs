using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.SpotCheck;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ViewModels.Features.Places;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The live verdict of each saved place for the chips of the Places tab (ui-design.md section 5.4, decided in section 10):
///              when the tab opens it decides each saved place through the same query the Here view uses, with the card of the user, for
///              at most <see cref="MaximumPlaces"/> places, <see cref="MaximumParallel"/> at a time. An answer is kept for
///              <see cref="CacheLifetime"/> per place, so reopening the tab does not cost new upstream calls. A place whose answer could
///              not be read shows "Can't check" and is read again at the next opening; the app never guesses free (ADR-0024). Saving the card
///              clears every answer, because each was decided with the old card.
/// </summary>
public sealed class PlaceVerdictsViewModel : ViewModelBase
{
	#region Constants
	/// <summary>
	/// The most places decided when the tab opens, which bounds the upstream calls.
	/// </summary>
	public const int MaximumPlaces = 10;

	/// <summary>
	/// The most decisions that run at the same time.
	/// </summary>
	public const int MaximumParallel = 3;
	#endregion

	#region Static Instances
	/// <summary>
	/// How long an answer is kept before the place is decided again.
	/// </summary>
	public static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(2);
	#endregion

	#region Fields
	/// <summary>
	/// Sends the decisions to the Application.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// Clock for the age of the answers.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Guards <see cref="entries"/>, which the parallel decisions write.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// What is known about each place: the answer, or that it is being read.
	/// </summary>
	private readonly Dictionary<SavedPlaceId, Entry> entries = [];
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PlaceVerdictsViewModel"/> class.
	/// </summary>
	/// <param name="sender">Sends the decisions to the Application.</param>
	/// <param name="clock">Clock for the age of the answers.</param>
	/// <param name="card">The card of the user; saving it clears the answers.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public PlaceVerdictsViewModel(ISender sender, TimeProvider clock, CardViewModel card)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(card);
		this.sender = sender;
		this.clock = clock;
		card.CardSaved += OnCardSaved;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Gets the chip of a place.
	/// </summary>
	/// <param name="place">The saved place.</param>
	/// <returns>The chip, or <see langword="null"/> when the place was not decided (yet), for example the eleventh place.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="place"/> is <see langword="null"/>.</exception>
	public PlaceVerdict? VerdictOf(PlaceShortcut place)
	{
		ArgumentNullException.ThrowIfNull(place);
		lock (gate)
		{
			return entries.TryGetValue(place.Id, out var entry) && entry.Point == place.Point ? entry.Verdict : null;
		}
	}

	/// <summary>
	/// Decides the places that have no fresh answer, at most <see cref="MaximumParallel"/> at a time. A place shows a spinner chip
	/// until its answer comes. Call it when the Places tab opens.
	/// </summary>
	/// <param name="places">The saved places in the order they are shown; only the first <see cref="MaximumPlaces"/> are decided.</param>
	/// <param name="cancellationToken">Cancels the decisions, for example when the tab closes.</param>
	/// <returns>A task that completes when every due place was decided.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="places"/> is <see langword="null"/>.</exception>
	public async Task RefreshAsync(IReadOnlyList<PlaceShortcut> places, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(places);
		var due = MarkDue(places.Take(MaximumPlaces));
		if (due.Count == 0)
		{
			return;
		}

		NotifyChanged();
		try
		{
			var options = new ParallelOptions { MaxDegreeOfParallelism = MaximumParallel, CancellationToken = cancellationToken };
			await Parallel.ForEachAsync(due, options, DecideAndKeepAsync).ConfigureAwait(false);
		}
		finally
		{
			DropLoading(due);
		}

		NotifyChanged();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Puts the spinner on every place without a fresh answer.
	/// </summary>
	/// <param name="places">The places to look at.</param>
	/// <returns>The places that must be decided, each with the spinner entry this call put in the cache.</returns>
	private List<Pending> MarkDue(IEnumerable<PlaceShortcut> places)
	{
		var now = clock.GetUtcNow();
		List<Pending> due = [];
		lock (gate)
		{
			foreach (var place in places)
			{
				if (entries.TryGetValue(place.Id, out var entry) && entry.Point == place.Point && entry.DecidedAt is { } at && now - at < CacheLifetime)
				{
					continue;
				}

				var loading = new Entry(place.Point, PlaceVerdict.Loading, null);
				entries[place.Id] = loading;
				due.Add(new Pending(place, loading));
			}
		}

		return due;
	}

	/// <summary>
	/// Decides one place and keeps the answer; an answer that is "can't check" is not kept as fresh, so that the next opening tries again.
	/// </summary>
	/// <param name="pending">The place to decide and its spinner entry.</param>
	/// <param name="cancellationToken">Cancels the decision.</param>
	/// <returns>A task that completes when the answer was kept.</returns>
	private async ValueTask DecideAndKeepAsync(Pending pending, CancellationToken cancellationToken)
	{
		var place = pending.Place;
		var verdict = await DecideAsync(place, cancellationToken).ConfigureAwait(false);
		var decidedAt = string.Equals(verdict.Tone, SpotStatusView.UnknownTone, StringComparison.Ordinal) ? (DateTimeOffset?)null : clock.GetUtcNow();
		lock (gate)
		{
			// The answer is dropped when a newer refresh or a card change replaced the spinner, because it may be stale.
			if (entries.TryGetValue(place.Id, out var current) && ReferenceEquals(current, pending.Loading))
			{
				entries[place.Id] = new Entry(place.Point, verdict, decidedAt);
			}
		}

		NotifyChanged();
	}

	/// <summary>
	/// Asks the Application for the decision of a place; a failed query or an unexpected failure becomes "can't check", never free.
	/// </summary>
	/// <param name="place">The place to decide.</param>
	/// <param name="cancellationToken">Cancels the decision.</param>
	/// <returns>The chip of the place.</returns>
	private async Task<PlaceVerdict> DecideAsync(PlaceShortcut place, CancellationToken cancellationToken)
	{
		try
		{
			var result = await sender.Send(new DecideSpotQuery(place.Point.Latitude, place.Point.Longitude, null), cancellationToken).ConfigureAwait(false);
			return result.IsSuccess ? PlaceVerdict.From(result.Value) : PlaceVerdict.CantCheck;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return PlaceVerdict.CantCheck;
		}
	}

	/// <summary>
	/// Removes the spinner of the places whose decision did not finish, for example because the tab closed. Only the entries this
	/// refresh put there are removed, so the spinner of a newer refresh stays.
	/// </summary>
	/// <param name="pending">The places that were marked.</param>
	private void DropLoading(IEnumerable<Pending> pending)
	{
		lock (gate)
		{
			foreach (var item in pending)
			{
				if (entries.TryGetValue(item.Place.Id, out var entry) && ReferenceEquals(entry, item.Loading))
				{
					entries.Remove(item.Place.Id);
				}
			}
		}
	}

	/// <summary>
	/// Forgets every answer when the card was saved, since the verdicts were decided with the old card.
	/// </summary>
	/// <param name="sender">The card view model.</param>
	/// <param name="e">Whether it is the first card.</param>
	private void OnCardSaved(object? sender, ValueEventArgs<bool> e)
	{
		lock (gate)
		{
			entries.Clear();
		}

		NotifyChanged();
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A place being decided and the spinner entry that stands for it, so the refresh can tell its own entry from a newer one.
	/// </summary>
	/// <param name="Place">The place.</param>
	/// <param name="Loading">The spinner entry this refresh put in the cache.</param>
	private sealed record Pending(PlaceShortcut Place, Entry Loading);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : What is known about one place.
	/// </summary>
	/// <param name="Point">The position that was decided, so that a moved place is decided again.</param>
	/// <param name="Verdict">The chip.</param>
	/// <param name="DecidedAt">When a lasting answer was read, or <see langword="null"/> while loading and for an answer that is not kept.</param>
	private sealed record Entry(GeoPoint Point, PlaceVerdict Verdict, DateTimeOffset? DecidedAt);
	#endregion
}
