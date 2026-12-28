using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.Domain.Features.ResidentCards.Aggregates;
using ParkingTracker.Domain.Features.ResidentCards.Errors;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ISettingsStore"/> of the phone once the server holds the account resources (ADR-0043): the card, the parked car
///              with its timer, the map layers, the appearance and the navigation app come from the API and are held in memory for the life of
///              the process; nothing of them is written to disk. The alerts
///              switch, the welcome mark and the permission snooze are device state and stay in the preferences of the phone.
///              A card, layer, appearance or navigation edit without a network is refused (<c>Account.Offline.NotSaved</c>), never queued; the
///              parked car and the timer are the one exception (the single pending write of <see cref="SessionResource"/>). A value that was never
///              loaded while offline is a temporary <see cref="SavedDataUnreadableException"/>, never "nothing saved". The card is checked against its
///              municipality before it is sent.
/// </summary>
internal sealed class ApiSettingsStore : ISettingsStore, IPendingWriteFlusher, IDisposable
{
	#region Fields
	/// <summary>
	/// The preferences of the phone, which hold the device state.
	/// </summary>
	private readonly IKeyValueStorage devicePreferences;

	/// <summary>
	/// The port of the card.
	/// </summary>
	private readonly ICardClient cards;

	/// <summary>
	/// The port of the preferences.
	/// </summary>
	private readonly IPreferencesClient preferences;

	/// <summary>
	/// The parked car and its timer.
	/// </summary>
	private readonly SessionResource session;

	/// <summary>
	/// The municipalities that a card is checked against.
	/// </summary>
	private readonly IReferenceData referenceData;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Tells this store that the data of the account was reset (sign-out or deletion).
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// The copy of the card.
	/// </summary>
	private readonly ResourceSlot<ParkingCard> cardSlot = new();

	/// <summary>
	/// The copy of the preferences.
	/// </summary>
	private readonly ResourceSlot<PreferencesDocument> preferencesSlot = new();

	/// <summary>
	/// Lets one write of the card or the preferences at a time run.
	/// </summary>
	private readonly SemaphoreSlim writeGate = new(1, 1);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiSettingsStore"/> class.
	/// </summary>
	/// <param name="devicePreferences">The preferences of the phone, which hold the device state.</param>
	/// <param name="cards">The port of the card.</param>
	/// <param name="preferences">The port of the preferences.</param>
	/// <param name="session">The parked car and its timer.</param>
	/// <param name="referenceData">The municipalities that a card is checked against.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="resetNotice">Tells this store that the data of the account was reset; the store listens until it is disposed.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ApiSettingsStore(
		IKeyValueStorage devicePreferences,
		ICardClient cards,
		IPreferencesClient preferences,
		SessionResource session,
		IReferenceData referenceData,
		TimeProvider clock,
		AccountDataResetNotice resetNotice)
	{
		ArgumentNullException.ThrowIfNull(devicePreferences);
		ArgumentNullException.ThrowIfNull(cards);
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(referenceData);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(resetNotice);
		this.devicePreferences = devicePreferences;
		this.cards = cards;
		this.preferences = preferences;
		this.session = session;
		this.referenceData = referenceData;
		this.clock = clock;
		this.resetNotice = resetNotice;
		resetNotice.DataReset += OnReset;
	}
	#endregion

	#region ISettingsStore Implementation
	/// <inheritdoc />
	public async Task<ParkingCard?> GetCardAsync()
	{
		var loaded = await cardSlot.LoadAsync(revision => cards.GetAsync(revision), ToCard, clock.GetUtcNow()).ConfigureAwait(false);
		return loaded.IsFailure ? throw Unreadable(loaded.Error, SavedDataUnreadableException.CardMessage) : cardSlot.Value;
	}

	/// <inheritdoc />
	public async Task SaveCardAsync(ParkingCard card)
	{
		ArgumentNullException.ThrowIfNull(card);
		var checkedCard = (await CreateCardAsync(card).ConfigureAwait(false)).ToParkingCard();
		await WriteCardAsync(checkedCard).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task ClearCardAsync()
	{
		await WriteCardAsync(null).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<ParkedCar?> GetCarAsync()
	{
		var state = await session.GetAsync().ConfigureAwait(false);
		return state.IsFailure ? throw Unreadable(state.Error, SavedDataUnreadableException.CarMessage) : state.Value.Car;
	}

	/// <inheritdoc />
	public async Task<CarSaveOutcome> SaveCarAsync(ParkedCar car)
	{
		ArgumentNullException.ThrowIfNull(car);
		return await session.ChangeAsync(car).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<SavedParking> GetParkingAsync()
	{
		var state = await session.GetAsync().ConfigureAwait(false);
		return state.IsFailure ? throw Unreadable(state.Error, SavedDataUnreadableException.CarMessage) : new SavedParking(state.Value.Car, state.Value.Timer);
	}

	/// <inheritdoc />
	public async Task<DateTimeOffset?> GetSavedCarTimeAsync()
	{
		return await session.GetSavedCarTimeAsync().ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<CarLeaveOutcome> LeaveCarAsync(ParkedCar expected)
	{
		ArgumentNullException.ThrowIfNull(expected);
		return await session.LeaveAsync(expected).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<ParkingTimer?> GetTimerAsync()
	{
		var state = await session.GetAsync().ConfigureAwait(false);
		return state.IsFailure ? throw Unreadable(state.Error, SavedDataUnreadableException.CarMessage) : state.Value.Timer;
	}

	/// <inheritdoc />
	public async Task<CarSaveOutcome> SaveTimerAsync(ParkingTimer timer)
	{
		ArgumentNullException.ThrowIfNull(timer);
		return await session.ChangeAsync(timer).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<CarSaveOutcome> ClearTimerAsync()
	{
		return await session.ChangeAsync((ParkingTimer?)null).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<bool> GetAlertsEnabledAsync() => SettingsJson.ParseAlertsEnabled(await devicePreferences.ReadAsync(SettingsJson.AlertsKey).ConfigureAwait(false));

	/// <inheritdoc />
	public Task SaveAlertsEnabledAsync(bool enabled) => devicePreferences.WriteAsync(SettingsJson.AlertsKey, SettingsJson.SerializeAlertsEnabled(enabled));

	/// <inheritdoc />
	public async Task<LayerSettings> GetLayersAsync()
	{
		var layers = (await ReadPreferencesAsync().ConfigureAwait(false))?.MapLayers;
		return layers is null ? new LayerSettings() : new LayerSettings(layers.Streets, layers.Spaces, layers.Works, layers.CarParks, layers.Chargers);
	}

	/// <inheritdoc />
	public async Task SaveLayersAsync(LayerSettings layers)
	{
		ArgumentNullException.ThrowIfNull(layers);
		await WritePreferencesAsync(new PreferencesDocument(null, MapLayers: new MapLayersDocument(layers.Streets, layers.Spaces, layers.Works, layers.CarParks, layers.Chargers))).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<bool> GetWelcomeSeenAsync() => string.Equals(await devicePreferences.ReadAsync(SettingsJson.WelcomeSeenKey).ConfigureAwait(false), "true", StringComparison.Ordinal);

	/// <inheritdoc />
	public Task SaveWelcomeSeenAsync() => devicePreferences.WriteAsync(SettingsJson.WelcomeSeenKey, "true");

	/// <inheritdoc />
	public async Task<DateTimeOffset?> GetPermissionSnoozeUntilAsync() => SettingsJson.ParsePermissionSnooze(await devicePreferences.ReadAsync(SettingsJson.PermissionSnoozeKey).ConfigureAwait(false));

	/// <inheritdoc />
	public Task SavePermissionSnoozeUntilAsync(DateTimeOffset until) => devicePreferences.WriteAsync(SettingsJson.PermissionSnoozeKey, SettingsJson.SerializePermissionSnooze(until));

	/// <inheritdoc />
	public async Task<AppearanceMode> GetAppearanceAsync()
	{
		var stored = (await ReadPreferencesAsync().ConfigureAwait(false))?.Appearance;
		return stored is not null && Enum.TryParse<AppearanceMode>(stored, ignoreCase: false, out var mode) && Enum.IsDefined(mode)
			? mode
			: AppearanceMode.FollowPhone;
	}

	/// <inheritdoc />
	public async Task SaveAppearanceAsync(AppearanceMode mode)
	{
		await WritePreferencesAsync(new PreferencesDocument(null, Appearance: mode.ToString())).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<NavigationApp> GetNavigationAppAsync()
	{
		var stored = (await ReadPreferencesAsync().ConfigureAwait(false))?.NavigationApp;
		return stored is not null && Enum.TryParse<NavigationApp>(stored, ignoreCase: false, out var app) && Enum.IsDefined(app)
			? app
			: NavigationApp.Waze;
	}

	/// <inheritdoc />
	public async Task SaveNavigationAppAsync(NavigationApp app)
	{
		await WritePreferencesAsync(new PreferencesDocument(null, NavigationApp: app.ToString())).ConfigureAwait(false);
	}
	#endregion

	#region IPendingWriteFlusher Implementation
	/// <inheritdoc />
	public async Task<bool> FlushAsync(CancellationToken cancellationToken = default)
	{
		return await session.FlushAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		resetNotice.DataReset -= OnReset;
		writeGate.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Forgets every copy in memory, after the account signed out or was deleted.
	/// </summary>
	/// <param name="sender">The notice.</param>
	/// <param name="e">Not used.</param>
	private void OnReset(object? sender, EventArgs e)
	{
		cardSlot.Forget();
		preferencesSlot.Forget();
		session.Forget();
	}

	/// <summary>
	/// Reads the preferences of the account: from memory, or from the server. A value that cannot be loaded gives <see langword="null"/>, and the
	/// caller answers the default: once the server holds the data, nothing of it is read from the phone (rule R13).
	/// </summary>
	/// <returns>A task with the preferences, or <see langword="null"/>.</returns>
	private async Task<PreferencesDocument?> ReadPreferencesAsync()
	{
		var loaded = await preferencesSlot.LoadAsync(
			async _ =>
			{
				var read = await preferences.GetAsync().ConfigureAwait(false);
				return read.IsFailure ? Result.Failure<ResourceRead<PreferencesDocument>>(read.Error) : Result.Success(ResourceReads.Found(0, read.Value));
			},
			document => document,
			clock.GetUtcNow()).ConfigureAwait(false);
		return loaded.IsSuccess ? preferencesSlot.Value : null;
	}

	/// <summary>
	/// Writes the fields that are set of a preferences document; the server keeps the fields that are not.
	/// </summary>
	/// <param name="change">The fields to change.</param>
	/// <returns>A task that completes when the server stored the change.</returns>
	/// <exception cref="InvalidOperationException">The phone is offline, or the server refused or failed.</exception>
	private async Task WritePreferencesAsync(PreferencesDocument change)
	{
		await writeGate.WaitAsync().ConfigureAwait(false);
		try
		{
			var saved = await preferences.SaveAsync(change).ConfigureAwait(false);
			if (saved.IsFailure)
			{
				throw new InvalidOperationException(WriteMessage(saved.Error));
			}

			var current = preferencesSlot.Value;
			var merged = current is null
				? change
				: current with
				{
					Appearance = change.Appearance ?? current.Appearance,
					NavigationApp = change.NavigationApp ?? current.NavigationApp,
					MapLayers = change.MapLayers ?? current.MapLayers,
				};
			preferencesSlot.Set(0, merged, clock.GetUtcNow());
		}
		finally
		{
			_ = writeGate.Release();
		}
	}

	/// <summary>
	/// Creates, replaces or deletes the card. A stale revision reads the card again and repeats the write once.
	/// </summary>
	/// <param name="card">The card to store, or <see langword="null"/> to delete it.</param>
	/// <returns>A task that completes when the server stored the change.</returns>
	/// <exception cref="InvalidOperationException">The phone is offline, or the server refused or failed.</exception>
	private async Task WriteCardAsync(ParkingCard? card)
	{
		await writeGate.WaitAsync().ConfigureAwait(false);
		try
		{
			for (var attempt = 0; attempt < 2; attempt++)
			{
				var loaded = await cardSlot.LoadAsync(revision => cards.GetAsync(revision), ToCard, clock.GetUtcNow()).ConfigureAwait(false);
				if (loaded.IsFailure)
				{
					throw new InvalidOperationException(WriteMessage(loaded.Error));
				}

				if (card is null && cardSlot.Revision is null)
				{
					return;
				}

				var written = card is null
					? await cards.DeleteAsync(cardSlot.Revision!.Value).ConfigureAwait(false)
					: await cards.PutAsync(ToDocument(card), cardSlot.Revision).ConfigureAwait(false);
				if (written.IsFailure)
				{
					throw new InvalidOperationException(WriteMessage(written.Error));
				}

				switch (written.Value.Outcome)
				{
					case ResourceWriteOutcome.Saved:
						cardSlot.Set(card is null ? null : written.Value.Revision, card, clock.GetUtcNow());
						return;
					case ResourceWriteOutcome.Stale:
						cardSlot.Forget();
						continue;
					default:
						throw new InvalidOperationException(AccountErrors.Refused().Message);
				}
			}

			throw new InvalidOperationException(AccountErrors.Server().Message);
		}
		finally
		{
			_ = writeGate.Release();
		}
	}

	/// <summary>
	/// Builds the card aggregate against the municipality the card names, so that the rules of the municipality hold before anything is sent.
	/// </summary>
	/// <param name="card">The card to save.</param>
	/// <returns>A task with the checked card.</returns>
	/// <exception cref="InvalidOperationException">The reference data is missing, or the card breaks a rule of its municipality.</exception>
	private async Task<ResidentCard> CreateCardAsync(ParkingCard card)
	{
		var data = await referenceData.GetReferenceDataAsync().ConfigureAwait(false);
		if (data.IsFailure)
		{
			throw new InvalidOperationException(data.Error.Message);
		}

		var municipality = data.Value.Municipalities.FirstOrDefault(candidate => string.Equals(candidate.Id, card.Municipality, StringComparison.Ordinal))
			?? throw new InvalidOperationException(ResidentCardErrors.MunicipalityMismatch.Message);
		var created = ResidentCard.Create(municipality, card);
		return created.IsFailure ? throw new InvalidOperationException(created.Error.Message) : created.Value;
	}

	/// <summary>
	/// Builds the exception of a value that cannot be read: a connection that is missing is temporary and never "nothing saved".
	/// </summary>
	/// <param name="error">The failure of the read.</param>
	/// <param name="whatMessage">What the user is told about the value that is meant.</param>
	/// <returns>The exception to throw.</returns>
	private static SavedDataUnreadableException Unreadable(Error error, string whatMessage)
	{
		var shown = AccountFailures.NotLoaded(error);
		return new SavedDataUnreadableException(shown?.Message ?? whatMessage, shown?.Code ?? error.Code, isTemporary: true);
	}

	/// <summary>
	/// Names what the user is told when a write failed: no connection, or the failure as it is.
	/// </summary>
	/// <param name="error">The failure.</param>
	/// <returns>The message.</returns>
	private static string WriteMessage(Error error)
	{
		return AccountFailures.NotSaved(error).Message;
	}

	/// <summary>
	/// Reads the card of a document.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The card.</returns>
	private static ParkingCard ToCard(CardDocument document)
	{
		return new ParkingCard(document.Municipality, document.Sector, new CardPeriod(document.ValidFrom, document.ValidTo), [.. document.Tolerances], [.. document.Mailles], [.. document.Lims], document.Number, document.Plate);
	}

	/// <summary>
	/// Builds the document of a card.
	/// </summary>
	/// <param name="card">The card.</param>
	/// <returns>The document.</returns>
	private static CardDocument ToDocument(ParkingCard card)
	{
		return new CardDocument(card.Municipality, card.Sector, card.Period.ValidFrom, card.Period.ValidTo, [.. card.Tolerances], [.. card.Mailles], [.. card.Lims], card.Number, card.Plate);
	}
	#endregion
}
