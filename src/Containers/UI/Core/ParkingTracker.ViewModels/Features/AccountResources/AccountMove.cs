using System.Globalization;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ProfileSync.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.ViewModels.Features.ProfileSync;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The one-time, per-device move of the driver's data from the phone to the account resources (ADR-0043 section 6). It reads the old
///              local data once, writes what the server does not hold yet, reads it back, and only then deletes the local copy. The marker
///              <c>pt.accountMove</c> holds <c>&lt;ownerHash&gt;:moved</c> after the server confirmed everything and <c>&lt;ownerHash&gt;:deleted</c> after the
///              local deletion; the two steps are separate so that a deletion that failed is repeated without writing again. The move runs only for
///              the account the phone is bound to, never uploads anything for another owner, and never deletes after a transient failure. A refusal
///              that a retry does not change is tried <see cref="MaximumPermanentTries"/> times and then reported as <c>Account.Move.Failed</c>;
///              the local data stays. When the key of the database was lost, nothing is readable and nothing is uploaded. Favourites are added only
///              when the server holds none with the same label within about a metre, so a move run twice never doubles them. Home and work are
///              uploaded only when the phone changed them since the last sync or never synced; the server already holds the rest from the profile. A section
///              that the phone cleared on purpose (a cleared marker that is not older than the last change of the section) is deleted on the server
///              when the server holds a copy, with <c>If-Match</c> and the revision read just before. The appearance, the navigation app and the map layers
///              (<c>pt.appearance</c>, <c>pt.navigationApp</c>, <c>pt.layers</c>, plain preferences that no lost key can make unreadable) are sent
///              first, field by field and only where the server holds no value, and read back; they are deleted with the rest.
/// </summary>
public sealed partial class AccountMove : IAccountMove
{
	#region Constants
	/// <summary>
	/// The key of the marker in the preferences.
	/// </summary>
	public const string MarkerKey = "pt.accountMove";

	/// <summary>
	/// The key that counts the runs that the server refused for good.
	/// </summary>
	public const string TriesKey = "pt.accountMoveTries";

	/// <summary>
	/// How many refused runs are made before the move reports <c>Account.Move.Failed</c> and stops.
	/// </summary>
	public const int MaximumPermanentTries = 3;

	/// <summary>
	/// The distance in degrees under which two favourites with the same label are one place (about a metre).
	/// </summary>
	public const double SamePlaceDegrees = 0.00001;

	/// <summary>
	/// How many times one write is repeated on a stale revision.
	/// </summary>
	private const int StaleRetries = 2;
	#endregion

	#region Fields
	/// <summary>
	/// The old profile on the phone.
	/// </summary>
	private readonly IProfileLocalStore local;

	/// <summary>
	/// The old settings of the phone: the parked car and the timer.
	/// </summary>
	private readonly ISettingsStore legacySettings;

	/// <summary>
	/// The port of the card.
	/// </summary>
	private readonly ICardClient cards;

	/// <summary>
	/// The port of the vehicle.
	/// </summary>
	private readonly IVehicleClient vehicles;

	/// <summary>
	/// The port of the places.
	/// </summary>
	private readonly IPlacesClient places;

	/// <summary>
	/// The port of the parking session.
	/// </summary>
	private readonly IParkingSessionClient sessions;

	/// <summary>
	/// The preferences that hold the marker.
	/// </summary>
	private readonly IKeyValueStorage preferences;

	/// <summary>
	/// The port of the preferences of the account.
	/// </summary>
	private readonly IPreferencesClient accountPreferences;

	/// <summary>
	/// Deletes the local copy.
	/// </summary>
	private readonly ILocalDataRemover remover;

	/// <summary>
	/// Tells the stores to forget what they hold in memory, so that they read the preferences the move wrote.
	/// </summary>
	private readonly DeviceDataResetNotice resetNotice;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AccountMove> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountMove"/> class.
	/// </summary>
	/// <param name="local">The old profile on the phone.</param>
	/// <param name="legacySettings">The old settings of the phone, which hold the parked car and the timer.</param>
	/// <param name="cards">The port of the card.</param>
	/// <param name="vehicles">The port of the vehicle.</param>
	/// <param name="places">The port of the places.</param>
	/// <param name="sessions">The port of the parking session.</param>
	/// <param name="preferences">The preferences that hold the marker.</param>
	/// <param name="accountPreferences">The port of the preferences of the account.</param>
	/// <param name="remover">Deletes the local copy.</param>
	/// <param name="resetNotice">Tells the stores to forget what they hold in memory after the preferences were moved.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AccountMove(
		IProfileLocalStore local,
		ISettingsStore legacySettings,
		ICardClient cards,
		IVehicleClient vehicles,
		IPlacesClient places,
		IParkingSessionClient sessions,
		IKeyValueStorage preferences,
		IPreferencesClient accountPreferences,
		ILocalDataRemover remover,
		DeviceDataResetNotice resetNotice,
		ILogger<AccountMove> logger)
	{
		ArgumentNullException.ThrowIfNull(local);
		ArgumentNullException.ThrowIfNull(legacySettings);
		ArgumentNullException.ThrowIfNull(cards);
		ArgumentNullException.ThrowIfNull(vehicles);
		ArgumentNullException.ThrowIfNull(places);
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(accountPreferences);
		ArgumentNullException.ThrowIfNull(remover);
		ArgumentNullException.ThrowIfNull(resetNotice);
		ArgumentNullException.ThrowIfNull(logger);
		this.local = local;
		this.legacySettings = legacySettings;
		this.cards = cards;
		this.vehicles = vehicles;
		this.places = places;
		this.sessions = sessions;
		this.preferences = preferences;
		this.accountPreferences = accountPreferences;
		this.remover = remover;
		this.resetNotice = resetNotice;
		this.logger = logger;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that the move is finished.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "The data of the account was moved to the server and the local copy was deleted")]
	private static partial void LogDeleted(ILogger logger);

	/// <summary>
	/// Logs a step that failed for a reason that a later run can overcome.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="step">The step.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "The move of the account data waits ({Step}); nothing is deleted")]
	private static partial void LogWaiting(ILogger logger, string step);

	/// <summary>
	/// Logs a step that the server refused for good.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="step">The step.</param>
	/// <param name="tries">How many runs were refused.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The server refused a step of the move ({Step}, run {Tries}); the local data stays")]
	private static partial void LogRefused(ILogger logger, string step, int tries);

	/// <summary>
	/// Logs that the data on the phone cannot be read, so nothing is moved.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The key of the local data was lost; there is nothing to move")]
	private static partial void LogKeyLost(ILogger logger);
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<ProfileSyncState> RunAsync(string ownerHash, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(ownerHash);
		var moved = $"{ownerHash}:moved";
		var deleted = $"{ownerHash}:deleted";
		var marker = await preferences.ReadAsync(MarkerKey).ConfigureAwait(false);
		if (string.Equals(marker, deleted, StringComparison.Ordinal))
		{
			return ProfileSyncState.Synced;
		}

		if (!string.Equals(marker, moved, StringComparison.Ordinal))
		{
			var outcome = await MoveAsync(ownerHash, cancellationToken).ConfigureAwait(false);
			if (outcome != Step.Done)
			{
				return await FinishFailedAsync(ownerHash, outcome).ConfigureAwait(false);
			}

			await preferences.WriteAsync(MarkerKey, moved).ConfigureAwait(false);
		}

		if (!await remover.RemoveAsync(cancellationToken).ConfigureAwait(false))
		{
			LogWaiting(logger, "delete");
			return ProfileSyncState.Error;
		}

		await preferences.WriteAsync(MarkerKey, deleted).ConfigureAwait(false);
		LogDeleted(logger);
		return ProfileSyncState.Synced;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Counts a refused run and turns the failed step into the state to show.
	/// </summary>
	/// <param name="ownerHash">The owner.</param>
	/// <param name="outcome">The failed step.</param>
	/// <returns>A task with the state.</returns>
	private async Task<ProfileSyncState> FinishFailedAsync(string ownerHash, Step outcome)
	{
		if (outcome == Step.Transient)
		{
			LogWaiting(logger, "write");
			return ProfileSyncState.Offline;
		}

		var tries = await ReadTriesAsync(ownerHash).ConfigureAwait(false) + 1;
		await preferences.WriteAsync(TriesKey, $"{ownerHash}:{tries}").ConfigureAwait(false);
		LogRefused(logger, "write", tries);
		return ProfileSyncState.Error;
	}

	/// <summary>
	/// Reads how many runs were refused for good for this owner.
	/// </summary>
	/// <param name="ownerHash">The owner.</param>
	/// <returns>A task with the count.</returns>
	private async Task<int> ReadTriesAsync(string ownerHash)
	{
		var stored = await preferences.ReadAsync(TriesKey).ConfigureAwait(false);
		var prefix = $"{ownerHash}:";
		return stored is not null && stored.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(stored.AsSpan(prefix.Length), CultureInfo.InvariantCulture, out var tries) ? tries : 0;
	}

	/// <summary>
	/// Reads the old data once and writes it to the server, then reads it back.
	/// </summary>
	/// <param name="ownerHash">The owner.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the move went.</returns>
	private async Task<Step> MoveAsync(string ownerHash, CancellationToken cancellationToken)
	{
		if (await ReadTriesAsync(ownerHash).ConfigureAwait(false) >= MaximumPermanentTries)
		{
			return Step.Permanent;
		}

		var moved = await MovePreferencesAsync(cancellationToken).ConfigureAwait(false);
		if (moved != Step.Done)
		{
			return moved;
		}

		var snapshot = await local.ReadAsync(cancellationToken).ConfigureAwait(false);
		if (snapshot.IsFailure)
		{
			return AfterUnreadable(snapshot);
		}

		var document = snapshot.Value.Document;
		var upload = snapshot.Value.State.IsDirty || snapshot.Value.State.BaseRevision is null;
		var steps = new List<Func<Task<Step>>>();
		if (upload && document.Card is { } card)
		{
			steps.Add(() => MoveCardAsync(card, cancellationToken));
		}

		if (upload && document.Vehicle is { } vehicle)
		{
			steps.Add(() => MoveVehicleAsync(vehicle, cancellationToken));
		}

		if (upload && (document.Home is not null || document.Work is not null || document.Favourites.Places.Count > 0))
		{
			steps.Add(() => MovePlacesAsync(document, cancellationToken));
		}

		AddClearedSteps(steps, snapshot.Value, upload, cancellationToken);
		steps.Add(() => MoveSessionAsync(cancellationToken));
		foreach (var step in steps)
		{
			var result = await step().ConfigureAwait(false);
			if (result != Step.Done)
			{
				return result;
			}
		}

		return Step.Done;
	}

	/// <summary>
	/// Decides what an unreadable local store means: nothing stored and a lost key leave nothing to move, a key that is not available yet is waited for.
	/// </summary>
	/// <param name="snapshot">The failed read.</param>
	/// <returns>How the move goes on.</returns>
	private Step AfterUnreadable(Result<ProfileSnapshot> snapshot)
	{
		if (!DeviceDataErrors.IsKeyLost(snapshot))
		{
			// The key is out of reach for now, the schema is newer than the app, a step failed or the database could not be read: the local data
			// may still be there, so it is never deleted unread. The next start tries again.
			return Step.Transient;
		}

		LogKeyLost(logger);
		return Step.Done;
	}

	/// <summary>
	/// Adds the steps that delete a section on the server that the phone cleared on purpose: the profile carries a cleared marker for the
	/// section, the section is absent on the phone and the clear is not older than the last change of the section on the phone. The phone
	/// changed since the last sync (or never synced), so its clear is newer than the copy the server took from the old profile.
	/// </summary>
	/// <param name="steps">The steps of the move.</param>
	/// <param name="snapshot">The old profile.</param>
	/// <param name="upload">Whether the phone changed since the last sync or never synced.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	private void AddClearedSteps(List<Func<Task<Step>>> steps, ProfileSnapshot snapshot, bool upload, CancellationToken cancellationToken)
	{
		var document = snapshot.Document;
		var cleared = document.Cleared;
		if (!upload || cleared is null)
		{
			return;
		}

		var times = snapshot.State.Times;
		if (document.Card is null && IsClearedAfter(cleared.Card, times.Card))
		{
			steps.Add(() => DeleteRevisionedAsync(cards, cancellationToken));
		}

		if (document.Vehicle is null && IsClearedAfter(cleared.Vehicle, times.Vehicle))
		{
			steps.Add(() => DeleteRevisionedAsync(vehicles, cancellationToken));
		}

		if (document.Home is null && IsClearedAfter(cleared.Home, times.Home))
		{
			steps.Add(() => ClearShortcutAsync(true, cancellationToken));
		}

		if (document.Work is null && IsClearedAfter(cleared.Work, times.Work))
		{
			steps.Add(() => ClearShortcutAsync(false, cancellationToken));
		}
	}

	/// <summary>
	/// Tells whether a clear is newer than the last change of the section.
	/// </summary>
	/// <param name="clearedAt">When the section was cleared, or <see langword="null"/> when it was not.</param>
	/// <param name="changedAt">When the section last changed, or <see langword="null"/> when it never did.</param>
	/// <returns><see langword="true"/> when the section was cleared and the clear is not older than the change.</returns>
	private static bool IsClearedAfter(DateTimeOffset? clearedAt, DateTimeOffset? changedAt) => clearedAt is { } cleared && (changedAt is null || cleared >= changedAt);

	/// <summary>
	/// Deletes a card or a vehicle on the server when it holds one.
	/// </summary>
	/// <typeparam name="TDocument">The document of the resource.</typeparam>
	/// <param name="client">The port of the resource.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the step went.</returns>
	private static async Task<Step> DeleteRevisionedAsync<TDocument>(IRevisionedResourceClient<TDocument> client, CancellationToken cancellationToken)
		where TDocument : class
	{
		for (var attempt = 0; attempt <= StaleRetries; attempt++)
		{
			var current = await client.GetAsync(null, cancellationToken).ConfigureAwait(false);
			if (current.IsFailure)
			{
				return Step.Transient;
			}

			if (current.Value.Outcome != ResourceReadOutcome.Found)
			{
				return Step.Done;
			}

			var step = Classify(await client.DeleteAsync(current.Value.Revision, cancellationToken).ConfigureAwait(false));
			if (step != Step.Stale)
			{
				return step;
			}
		}

		return Step.Transient;
	}

	/// <summary>
	/// Clears the home or the work on the server when it holds one.
	/// </summary>
	/// <param name="isHome">Whether the home (<see langword="true"/>) or the work is meant.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the step went.</returns>
	private async Task<Step> ClearShortcutAsync(bool isHome, CancellationToken cancellationToken)
	{
		for (var attempt = 0; attempt <= StaleRetries; attempt++)
		{
			var current = await places.GetAsync(null, cancellationToken).ConfigureAwait(false);
			if (current.IsFailure)
			{
				return Step.Transient;
			}

			var held = current.Value.Outcome == ResourceReadOutcome.Found ? current.Value.Document : null;
			if (held is null || (isHome ? held.Home : held.Work) is null)
			{
				return Step.Done;
			}

			var step = Classify(await places.ClearShortcutAsync(isHome, current.Value.Revision, cancellationToken).ConfigureAwait(false));
			if (step != Step.Stale)
			{
				return step;
			}
		}

		return Step.Transient;
	}

	/// <summary>
	/// Moves the card and checks it by reading it back.
	/// </summary>
	/// <param name="section">The card on the phone.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the step went.</returns>
	private async Task<Step> MoveCardAsync(ProfileCardSection section, CancellationToken cancellationToken)
	{
		var document = new CardDocument(section.Municipality, section.Sector, section.ValidFrom, section.ValidTo, section.Tolerances, section.Mailles, section.Lims, section.Number, section.Plate);
		var written = await WriteRevisionedAsync(cards, document, cancellationToken).ConfigureAwait(false);
		if (written != Step.Done)
		{
			return written;
		}

		var back = await cards.GetAsync(null, cancellationToken).ConfigureAwait(false);
		return back.IsSuccess && back.Value.Outcome == ResourceReadOutcome.Found && back.Value.Document is { } read && string.Equals(read.Municipality, document.Municipality, StringComparison.Ordinal) && string.Equals(read.Number, document.Number, StringComparison.Ordinal)
			? Step.Done
			: Step.Transient;
	}

	/// <summary>
	/// Moves the vehicle and checks it by reading it back.
	/// </summary>
	/// <param name="section">The vehicle on the phone.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the step went.</returns>
	private async Task<Step> MoveVehicleAsync(ProfileVehicleSection section, CancellationToken cancellationToken)
	{
		var written = await WriteRevisionedAsync(vehicles, section, cancellationToken).ConfigureAwait(false);
		if (written != Step.Done)
		{
			return written;
		}

		var back = await vehicles.GetAsync(null, cancellationToken).ConfigureAwait(false);
		return back.IsSuccess && back.Value.Outcome == ResourceReadOutcome.Found && back.Value.Document is { } read && string.Equals(read.Make, section.Make, StringComparison.Ordinal) && string.Equals(read.Model, section.Model, StringComparison.Ordinal)
			? Step.Done
			: Step.Transient;
	}

	/// <summary>
	/// Writes a document over the resource: the phone's data wins, because it changed since the last sync.
	/// </summary>
	/// <typeparam name="TDocument">The document of the resource.</typeparam>
	/// <param name="client">The port of the resource.</param>
	/// <param name="document">The document to write.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the step went.</returns>
	private static async Task<Step> WriteRevisionedAsync<TDocument>(IRevisionedResourceClient<TDocument> client, TDocument document, CancellationToken cancellationToken)
		where TDocument : class
	{
		for (var attempt = 0; attempt <= StaleRetries; attempt++)
		{
			var current = await client.GetAsync(null, cancellationToken).ConfigureAwait(false);
			if (current.IsFailure)
			{
				return Step.Transient;
			}

			var revision = current.Value.Outcome == ResourceReadOutcome.Found ? current.Value.Revision : (long?)null;
			var put = await client.PutAsync(document, revision, cancellationToken).ConfigureAwait(false);
			var step = Classify(put);
			if (step != Step.Stale)
			{
				return step;
			}
		}

		return Step.Transient;
	}

	/// <summary>
	/// Moves the home, the work and the favourites, then checks them by reading the list back.
	/// </summary>
	/// <param name="profile">The old profile.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the step went.</returns>
	private async Task<Step> MovePlacesAsync(ProfileDocument profile, CancellationToken cancellationToken)
	{
		for (var attempt = 0; attempt <= StaleRetries; attempt++)
		{
			var current = await places.GetAsync(null, cancellationToken).ConfigureAwait(false);
			if (current.IsFailure)
			{
				return Step.Transient;
			}

			var server = current.Value.Outcome == ResourceReadOutcome.Found ? current.Value.Document! : new PlacesDocument(null, null, []);
			var revision = current.Value.Outcome == ResourceReadOutcome.Found ? current.Value.Revision : 0;
			var step = await SendMissingPlacesAsync(profile, server, revision, cancellationToken).ConfigureAwait(false);
			if (step != Step.Stale)
			{
				return step == Step.Done ? await VerifyPlacesAsync(profile, cancellationToken).ConfigureAwait(false) : step;
			}
		}

		return Step.Transient;
	}

	/// <summary>
	/// Sends the home, the work and the favourites that the server does not hold yet, each command on the revision the previous one returned.
	/// </summary>
	/// <param name="profile">The old profile.</param>
	/// <param name="server">The list on the server.</param>
	/// <param name="revision">The revision of the list on the server, 0 when it holds none.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the commands went; <see cref="Step.Stale"/> asks for a new read.</returns>
	private async Task<Step> SendMissingPlacesAsync(ProfileDocument profile, PlacesDocument server, long revision, CancellationToken cancellationToken)
	{
		var current = revision;
		if (profile.Home is { } home)
		{
			var sent = await places.SetShortcutAsync(true, ToPlace(home.Label, home.Latitude, home.Longitude, home.AddressText), current, cancellationToken).ConfigureAwait(false);
			var step = Next(sent, ref current);
			if (step != Step.Done)
			{
				return step;
			}
		}

		if (profile.Work is { } work)
		{
			var sent = await places.SetShortcutAsync(false, ToPlace(work.Label, work.Latitude, work.Longitude, work.AddressText), current, cancellationToken).ConfigureAwait(false);
			var step = Next(sent, ref current);
			if (step != Step.Done)
			{
				return step;
			}
		}

		foreach (var favourite in profile.Favourites.Places.Where(place => !IsKnown(server, place)))
		{
			var sent = await places.AddFavouriteAsync(ToPlace(favourite.Label, favourite.Latitude, favourite.Longitude, favourite.AddressText), current, cancellationToken).ConfigureAwait(false);
			var step = Next(sent, ref current);
			if (step != Step.Done)
			{
				return step;
			}
		}

		return Step.Done;
	}

	/// <summary>
	/// Reads the list back and checks that everything the phone held is there.
	/// </summary>
	/// <param name="profile">The old profile.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the check went.</returns>
	private async Task<Step> VerifyPlacesAsync(ProfileDocument profile, CancellationToken cancellationToken)
	{
		var back = await places.GetAsync(null, cancellationToken).ConfigureAwait(false);
		if (back.IsFailure || back.Value.Outcome != ResourceReadOutcome.Found || back.Value.Document is not { } read)
		{
			return Step.Transient;
		}

		var complete = (profile.Home is null || read.Home is not null)
			&& (profile.Work is null || read.Work is not null)
			&& profile.Favourites.Places.All(place => IsKnown(read, place));
		return complete ? Step.Done : Step.Transient;
	}

	/// <summary>
	/// Moves the appearance, the navigation app and the map layers that the phone kept in its preferences: a field goes to the server only
	/// when the server holds no value for it, then the server is read again and must hold every field. Nothing kept means nothing to do.
	/// </summary>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the step went.</returns>
	private async Task<Step> MovePreferencesAsync(CancellationToken cancellationToken)
	{
		var appearance = await preferences.ReadAsync(SettingsJson.AppearanceKey).ConfigureAwait(false);
		var navigation = await preferences.ReadAsync(SettingsJson.NavigationAppKey).ConfigureAwait(false);
		var layers = await preferences.ReadAsync(SettingsJson.LayersKey).ConfigureAwait(false);
		if (appearance is null && navigation is null && layers is null)
		{
			return Step.Done;
		}

		var server = await accountPreferences.GetAsync(cancellationToken).ConfigureAwait(false);
		if (server.IsFailure)
		{
			return Step.Transient;
		}

		var change = new PreferencesDocument(
			null,
			appearance is not null && server.Value.Appearance is null ? SettingsJson.ParseAppearance(appearance).ToString() : null,
			navigation is not null && server.Value.NavigationApp is null ? SettingsJson.ParseNavigationApp(navigation).ToString() : null,
			layers is not null && server.Value.MapLayers is null ? ToDocument(SettingsJson.ParseLayers(layers)) : null);
		if (change.Appearance is null && change.NavigationApp is null && change.MapLayers is null)
		{
			return Step.Done;
		}

		if ((await accountPreferences.SaveAsync(change, cancellationToken).ConfigureAwait(false)).IsFailure)
		{
			return Step.Transient;
		}

		var back = await accountPreferences.GetAsync(cancellationToken).ConfigureAwait(false);
		var complete = back.IsSuccess
			&& (appearance is null || back.Value.Appearance is not null)
			&& (navigation is null || back.Value.NavigationApp is not null)
			&& (layers is null || back.Value.MapLayers is not null);
		if (!complete)
		{
			return Step.Transient;
		}

		// The settings store may hold the answer it read before the move (no values): it must read the server again.
		resetNotice.Raise();
		return Step.Done;
	}

	/// <summary>
	/// Builds the document of the map layers.
	/// </summary>
	/// <param name="layers">The layers.</param>
	/// <returns>The document.</returns>
	private static MapLayersDocument ToDocument(LayerSettings layers)
	{
		return new MapLayersDocument(layers.Streets, layers.Spaces, layers.Works, layers.CarParks, layers.Chargers);
	}

	/// <summary>
	/// Moves the parked car and its timer. The session that is newer wins: a car that the server holds with a later <c>parkedAt</c> is kept.
	/// </summary>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with how the step went.</returns>
	private async Task<Step> MoveSessionAsync(CancellationToken cancellationToken)
	{
		ParkingTracker.Domain.Features.Cars.ValueObjects.ParkedCar? car;
		ParkingTracker.Domain.Features.Cars.ValueObjects.Timers.ParkingTimer? timer;
		try
		{
			car = await legacySettings.GetCarAsync().ConfigureAwait(false);
			timer = await legacySettings.GetTimerAsync().ConfigureAwait(false);
		}
		catch (SavedDataUnreadableException exception) when (!exception.IsTemporary)
		{
			return Step.Done;
		}
		catch (SavedDataUnreadableException)
		{
			return Step.Transient;
		}

		if (car is null)
		{
			return Step.Done;
		}

		var document = new ParkingSessionDocument(
			car.Time,
			car.Point.Latitude,
			car.Point.Longitude,
			null,
			string.IsNullOrWhiteSpace(car.Where) ? null : car.Where,
			null,
			timer is not null && timer.End > car.Time ? new TimerDocument(timer.End, timer.Minutes) : null);
		for (var attempt = 0; attempt <= StaleRetries; attempt++)
		{
			var current = await sessions.GetAsync(null, cancellationToken).ConfigureAwait(false);
			if (current.IsFailure)
			{
				return Step.Transient;
			}

			if (current.Value.Outcome == ResourceReadOutcome.Found && current.Value.Document!.ParkedAt >= document.ParkedAt)
			{
				return Step.Done;
			}

			var revision = current.Value.Outcome == ResourceReadOutcome.Found ? current.Value.Revision : (long?)null;
			var step = Classify(await sessions.PutAsync(document, revision, cancellationToken).ConfigureAwait(false));
			if (step == Step.Stale)
			{
				continue;
			}

			if (step != Step.Done)
			{
				return step;
			}

			var back = await sessions.GetAsync(null, cancellationToken).ConfigureAwait(false);
			return back.IsSuccess && back.Value.Outcome == ResourceReadOutcome.Found && back.Value.Document!.ParkedAt == document.ParkedAt ? Step.Done : Step.Transient;
		}

		return Step.Transient;
	}

	/// <summary>
	/// Turns the answer of a write into the step that follows, and takes the new revision of a list command.
	/// </summary>
	/// <param name="sent">The answer.</param>
	/// <param name="revision">The revision of the list, updated when the command was saved.</param>
	/// <returns>The step.</returns>
	private static Step Next(Result<ResourceWrite> sent, ref long revision)
	{
		var step = Classify(sent);
		if (step == Step.Done)
		{
			revision = sent.Value.Revision;
		}

		return step;
	}

	/// <summary>
	/// Sorts the answer of a write: saved, stale (read again), refused for good, or a failure that a later run can overcome.
	/// </summary>
	/// <param name="written">The answer.</param>
	/// <returns>The step.</returns>
	private static Step Classify(Result<ResourceWrite> written)
	{
		if (written.IsFailure)
		{
			return Step.Transient;
		}

		return written.Value.Outcome switch
		{
			ResourceWriteOutcome.Saved => Step.Done,
			ResourceWriteOutcome.Stale => Step.Stale,
			_ => Step.Permanent,
		};
	}

	/// <summary>
	/// Builds the document of a place.
	/// </summary>
	/// <param name="label">The label.</param>
	/// <param name="latitude">The latitude.</param>
	/// <param name="longitude">The longitude.</param>
	/// <param name="addressText">The address text.</param>
	/// <returns>The document.</returns>
	private static PlaceDocument ToPlace(string? label, double latitude, double longitude, string? addressText) => new(label, latitude, longitude, addressText);

	/// <summary>
	/// Tells whether the list holds a favourite with the same label within about a metre.
	/// </summary>
	/// <param name="list">The list.</param>
	/// <param name="place">The favourite of the phone.</param>
	/// <returns><see langword="true"/> when the list holds it.</returns>
	private static bool IsKnown(PlacesDocument list, ProfileFavouritePlace place)
	{
		return list.Favourites.Any(known =>
			string.Equals(known.Label, place.Label, StringComparison.Ordinal)
			&& Math.Abs(known.Latitude - place.Latitude) < SamePlaceDegrees
			&& Math.Abs(known.Longitude - place.Longitude) < SamePlaceDegrees);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : How a step of the move went.
	/// </summary>
	private enum Step
	{
		/// <summary>
		/// The server holds the data.
		/// </summary>
		Done = 0,

		/// <summary>
		/// The revision changed; read again and repeat.
		/// </summary>
		Stale = 1,

		/// <summary>
		/// The server cannot be reached or failed; try again later, delete nothing.
		/// </summary>
		Transient = 2,

		/// <summary>
		/// The server refused for good.
		/// </summary>
		Permanent = 3,
	}
	#endregion
}
