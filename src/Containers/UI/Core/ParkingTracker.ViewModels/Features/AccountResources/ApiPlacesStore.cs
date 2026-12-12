using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IPlacesStore"/> of the phone once the server holds the account resources (ADR-0043): the home, the work and the
///              favourites come from <c>/me/places</c> and are held in memory only. Every change is a command with <c>If-Match</c> and the revision
///              of the list, checked against the <see cref="SavedPlaces"/> aggregate first so that the rules of the list hold as before. A stale
///              revision reads the list again and repeats the command once. A change without a network is refused with the message
///              <c>Account.Offline.NotSaved</c> and never queued. While the flag <c>accountResources</c> is off every call goes to the device store.
/// </summary>
internal sealed class ApiPlacesStore : IPlacesStore, IDisposable
{
	#region Static Instances
	/// <summary>
	/// The id that the phone gives the home, which the server does not number.
	/// </summary>
	private static readonly SavedPlaceId HomeId = new(new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1));

	/// <summary>
	/// The id that the phone gives the work, which the server does not number.
	/// </summary>
	private static readonly SavedPlaceId WorkId = new(new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2));

	/// <summary>
	/// The list that the server holds when it holds none.
	/// </summary>
	private static readonly PlacesDocument Empty = new(null, null, []);
	#endregion

	#region Fields
	/// <summary>
	/// The store of the previous release, used while the flag is off.
	/// </summary>
	private readonly IPlacesStore legacy;

	/// <summary>
	/// The port of the places.
	/// </summary>
	private readonly IPlacesClient client;

	/// <summary>
	/// The client configuration, which carries the flag.
	/// </summary>
	private readonly AccountResourcesSwitch configuration;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Tells this store that the data of the account was wiped or replaced.
	/// </summary>
	private readonly DeviceDataResetNotice resetNotice;

	/// <summary>
	/// The copy in memory.
	/// </summary>
	private readonly ResourceSlot<PlacesDocument> slot = new();

	/// <summary>
	/// Lets one command at a time run.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiPlacesStore"/> class.
	/// </summary>
	/// <param name="legacy">The store of the previous release.</param>
	/// <param name="client">The port of the places.</param>
	/// <param name="configuration">The client configuration, which carries the flag.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="resetNotice">Tells this store that the data of the account was wiped.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ApiPlacesStore(IPlacesStore legacy, IPlacesClient client, AccountResourcesSwitch configuration, TimeProvider clock, DeviceDataResetNotice resetNotice)
	{
		ArgumentNullException.ThrowIfNull(legacy);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(configuration);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(resetNotice);
		this.legacy = legacy;
		this.client = client;
		this.configuration = configuration;
		this.clock = clock;
		this.resetNotice = resetNotice;
		resetNotice.StaleRowsRemoved += OnReset;
	}
	#endregion

	#region IPlacesStore Implementation
	/// <inheritdoc />
	public async Task<IReadOnlyList<PlaceShortcut>> GetPlacesAsync(CancellationToken cancellationToken = default)
	{
		if (!await configuration.IsOnAsync().ConfigureAwait(false))
		{
			return await legacy.GetPlacesAsync(cancellationToken).ConfigureAwait(false);
		}

		var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
		if (loaded.IsFailure)
		{
			throw ToUnreadable(loaded.Error);
		}

		return ToShortcuts(slot.Value ?? Empty);
	}

	/// <inheritdoc />
	public async Task<Result> SavePlaceAsync(PlaceKind kind, GeoPoint point, string? addressText, CancellationToken cancellationToken = default)
	{
		if (!await configuration.IsOnAsync().ConfigureAwait(false))
		{
			return await legacy.SavePlaceAsync(kind, point, addressText, cancellationToken).ConfigureAwait(false);
		}

		ThrowIfNotShortcut(kind);
		var isHome = kind == PlaceKind.Home;
		return await CommandAsync(
			list => isHome ? list.SetHome(kind.ToString(), point, addressText) : list.SetWork(kind.ToString(), point, addressText),
			(revision, token) => client.SetShortcutAsync(isHome, new PlaceDocument(null, point.Latitude, point.Longitude, addressText), revision, token),
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task ClearPlaceAsync(PlaceKind kind, CancellationToken cancellationToken = default)
	{
		if (!await configuration.IsOnAsync().ConfigureAwait(false))
		{
			await legacy.ClearPlaceAsync(kind, cancellationToken).ConfigureAwait(false);
			return;
		}

		ThrowIfNotShortcut(kind);
		var isHome = kind == PlaceKind.Home;
		var cleared = await CommandAsync(
			list => list.Remove(isHome ? HomeId : WorkId),
			(revision, token) => client.ClearShortcutAsync(isHome, revision, token),
			cancellationToken).ConfigureAwait(false);
		ThrowIfFailed(cleared);
	}

	/// <inheritdoc />
	public async Task<Result> AddFavouriteAsync(string label, GeoPoint point, string? addressText, CancellationToken cancellationToken = default)
	{
		if (!await configuration.IsOnAsync().ConfigureAwait(false))
		{
			return await legacy.AddFavouriteAsync(label, point, addressText, cancellationToken).ConfigureAwait(false);
		}

		return await CommandAsync(
			list => list.AddFavourite(label, point, addressText),
			(revision, token) => client.AddFavouriteAsync(new PlaceDocument(label, point.Latitude, point.Longitude, addressText), revision, token),
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<Result> UpdateFavouriteAsync(SavedPlaceId id, string label, GeoPoint point, string? addressText, CancellationToken cancellationToken = default)
	{
		if (!await configuration.IsOnAsync().ConfigureAwait(false))
		{
			return await legacy.UpdateFavouriteAsync(id, label, point, addressText, cancellationToken).ConfigureAwait(false);
		}

		return await CommandAsync(
			list => list.UpdateFavourite(id, label, point, addressText),
			(revision, token) => client.ReplaceFavouriteAsync(id.Value, new PlaceDocument(label, point.Latitude, point.Longitude, addressText), revision, token),
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task RemoveFavouriteAsync(SavedPlaceId id, CancellationToken cancellationToken = default)
	{
		if (!await configuration.IsOnAsync().ConfigureAwait(false))
		{
			await legacy.RemoveFavouriteAsync(id, cancellationToken).ConfigureAwait(false);
			return;
		}

		var removed = await CommandAsync(
			list => list.Remove(id),
			(revision, token) => client.RemoveFavouriteAsync(id.Value, revision, token),
			cancellationToken).ConfigureAwait(false);
		ThrowIfFailed(removed);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		resetNotice.StaleRowsRemoved -= OnReset;
		gate.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Forgets the copy, after the data of the account was wiped.
	/// </summary>
	/// <param name="sender">The notice.</param>
	/// <param name="e">Not used.</param>
	private void OnReset(object? sender, EventArgs e) => slot.Forget();

	/// <summary>
	/// Loads the list from memory or from the server.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the list, or the failure.</returns>
	private Task<Result> LoadAsync(CancellationToken cancellationToken)
	{
		return slot.LoadAsync(revision => client.GetAsync(revision, cancellationToken), document => document, clock.GetUtcNow());
	}

	/// <summary>
	/// Checks a change against the aggregate, sends it, and repeats it once on a stale revision.
	/// </summary>
	/// <param name="apply">Applies the change to the aggregate; its failure is the answer.</param>
	/// <param name="send">Sends the command with the revision of the list (0 when the server holds none).</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the outcome; a failure carries the message to show.</returns>
	private async Task<Result> CommandAsync(
		Func<SavedPlaces, Result> apply,
		Func<long, CancellationToken, Task<Result<ResourceWrite>>> send,
		CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			for (var attempt = 0; attempt < 2; attempt++)
			{
				var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
				if (loaded.IsFailure)
				{
					return Failed(loaded.Error);
				}

				var list = Restore(slot.Value ?? Empty);
				if (list.IsFailure)
				{
					return Result.Failure(list.Error, list.ResultExceptionType);
				}

				var applied = apply(list.Value);
				if (applied.IsFailure)
				{
					return applied;
				}

				var sent = await send(slot.Revision ?? 0, cancellationToken).ConfigureAwait(false);
				if (sent.IsFailure)
				{
					return Failed(sent.Error);
				}

				switch (sent.Value.Outcome)
				{
					case ResourceWriteOutcome.Saved:
						slot.Forget();
						return Result.Success();
					case ResourceWriteOutcome.Stale:
						slot.Forget();
						continue;
					default:
						return Result.Failure(AccountErrors.Refused());
				}
			}

			return Result.Failure(AccountErrors.Server());
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <summary>
	/// Builds the aggregate of a document, so that the rules of the list are checked before anything is sent.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The aggregate, or the failure.</returns>
	private static Result<SavedPlaces> Restore(PlacesDocument document)
	{
		var stored = new List<StoredPlace>();
		if (document.Home is { } home)
		{
			stored.Add(new StoredPlace(HomeId, PlaceKind.Home, PlaceKind.Home.ToString(), new GeoPoint(home.Latitude, home.Longitude), home.AddressText));
		}

		if (document.Work is { } work)
		{
			stored.Add(new StoredPlace(WorkId, PlaceKind.Work, PlaceKind.Work.ToString(), new GeoPoint(work.Latitude, work.Longitude), work.AddressText));
		}

		stored.AddRange(document.Favourites.Select(favourite => new StoredPlace(new SavedPlaceId(favourite.Id), PlaceKind.Favourite, favourite.Label, new GeoPoint(favourite.Latitude, favourite.Longitude), favourite.AddressText)));
		return SavedPlaces.Restore(SavedPlacesId.New(), stored);
	}

	/// <summary>
	/// Turns a document into the shortcuts the screens show: home, work, then the favourites.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The shortcuts.</returns>
	private static List<PlaceShortcut> ToShortcuts(PlacesDocument document)
	{
		var shortcuts = new List<PlaceShortcut>();
		if (document.Home is { } home)
		{
			shortcuts.Add(new PlaceShortcut(HomeId, PlaceKind.Home, PlaceKind.Home.ToString(), new GeoPoint(home.Latitude, home.Longitude), home.AddressText ?? string.Empty));
		}

		if (document.Work is { } work)
		{
			shortcuts.Add(new PlaceShortcut(WorkId, PlaceKind.Work, PlaceKind.Work.ToString(), new GeoPoint(work.Latitude, work.Longitude), work.AddressText ?? string.Empty));
		}

		shortcuts.AddRange(document.Favourites.Select(favourite => new PlaceShortcut(new SavedPlaceId(favourite.Id), PlaceKind.Favourite, favourite.Label ?? string.Empty, new GeoPoint(favourite.Latitude, favourite.Longitude), favourite.AddressText ?? string.Empty)));
		return shortcuts;
	}

	/// <summary>
	/// Turns a failure of the server or the network into the result the screen shows: no connection means "not saved".
	/// </summary>
	/// <param name="error">The failure.</param>
	/// <returns>The failed result.</returns>
	private static Result Failed(Error error)
	{
		return Result.Failure(AccountFailures.NotSaved(error));
	}

	/// <summary>
	/// Builds the exception of a list that cannot be read; a missing connection is temporary.
	/// </summary>
	/// <param name="error">The failure.</param>
	/// <returns>The exception.</returns>
	private static SavedDataUnreadableException ToUnreadable(Error error)
	{
		var shown = AccountFailures.NotLoaded(error);
		return new SavedDataUnreadableException(shown?.Message ?? SavedDataUnreadableException.PlacesMessage, shown?.Code ?? error.Code, isTemporary: true);
	}

	/// <summary>
	/// Throws the failure of a command whose caller has no result to return.
	/// </summary>
	/// <param name="result">The outcome.</param>
	/// <exception cref="InvalidOperationException">The outcome is a failure.</exception>
	private static void ThrowIfFailed(Result result)
	{
		if (result.IsFailure)
		{
			throw new InvalidOperationException(result.Error.Message);
		}
	}

	/// <summary>
	/// Refuses a kind that is not a shortcut.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <exception cref="ArgumentOutOfRangeException">The kind is a favourite.</exception>
	private static void ThrowIfNotShortcut(PlaceKind kind)
	{
		if (kind is not (PlaceKind.Home or PlaceKind.Work))
		{
			throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only the home and the work are saved as shortcuts.");
		}
	}
	#endregion
}
