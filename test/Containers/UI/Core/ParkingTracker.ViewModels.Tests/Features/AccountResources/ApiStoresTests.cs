using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the stores that serve the account resources (ADR-0043): reads are held in
///              memory and revalidated, an unreadable value while offline is a temporary failure, and an edit without a network is refused.
/// </summary>
public sealed class ApiStoresTests
{
	#region Fields
	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The reset notice.
	/// </summary>
	private readonly AccountDataResetNotice notice = new();
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds the settings store over the scripted collaborators.
	/// </summary>
	/// <param name="device">The preferences of the phone.</param>
	/// <param name="cards">The port of the card.</param>
	/// <param name="preferences">The port of the preferences.</param>
	/// <returns>The store.</returns>
	private ApiSettingsStore CreateSettings(IKeyValueStorage device, ICardClient cards, IPreferencesClient preferences)
	{
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<ReferenceDataSet>(AccountErrors.ReferenceDataUnavailable()));
		var session = new SessionResource(Substitute.For<IParkingSessionClient>(), clock, NullLogger<SessionResource>.Instance);
		return new ApiSettingsStore(device, cards, preferences, session, referenceData, clock, notice);
	}

	/// <summary>
	/// Builds the settings store over a session.
	/// </summary>
	/// <param name="session">The parked car and its timer.</param>
	/// <returns>The store.</returns>
	private ApiSettingsStore CreateSettings(SessionResource session) => new(Substitute.For<IKeyValueStorage>(), Substitute.For<ICardClient>(), Substitute.For<IPreferencesClient>(), session, Substitute.For<IReferenceData>(), clock, notice);
	#endregion

	#region Places Tests
	/// <summary>
	/// Verifies that places are read once and then served from memory, with home first.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Places_ShouldReadOnceAndServeFromMemory()
	{
		var client = Substitute.For<IPlacesClient>();
		var document = new PlacesDocument(new PlaceDocument(null, 50.84, 4.35, "Rue"), null, [new FavouriteDocument(Guid.NewGuid(), "Gym", 50.85, 4.36, null)]);
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(2, document)));
		using var store = new ApiPlacesStore(client, clock, notice);

		var first = await store.GetPlacesAsync();
		_ = await store.GetPlacesAsync();

		first.Select(place => place.Kind).Should().Equal(PlaceKind.Home, PlaceKind.Favourite);
		await client.Received(1).GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that places that were never loaded while offline are a temporary failure, never an empty list.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Places_OfflineNeverLoaded_ShouldThrowTemporaryUnreadable()
	{
		var client = Substitute.For<IPlacesClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<PlacesDocument>>(AccountErrors.Network()));
		using var store = new ApiPlacesStore(client, clock, notice);

		var read = async () => await store.GetPlacesAsync().ConfigureAwait(false);

		(await read.Should().ThrowAsync<SavedDataUnreadableException>()).Which.IsTemporary.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that saving the home sends the command with the revision of the list and that a refusal without a network says "not saved".
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Places_SaveHome_ShouldSendTheRevisionAndRefuseWhenOffline()
	{
		var client = Substitute.For<IPlacesClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(4, new PlacesDocument(null, null, []))));
		client.SetShortcutAsync(true, Arg.Any<PlaceDocument>(), 4, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(5)), Result.Failure<ResourceWrite>(AccountErrors.Network()));
		using var store = new ApiPlacesStore(client, clock, notice);

		var saved = await store.SavePlaceAsync(PlaceKind.Home, new GeoPoint(50.84, 4.35), "Rue");
		var offline = await store.SavePlaceAsync(PlaceKind.Home, new GeoPoint(50.84, 4.35), "Rue");

		saved.IsSuccess.Should().BeTrue();
		offline.Error.Code.Should().Be(AccountErrors.OfflineNotSavedCode);
	}

	/// <summary>
	/// Verifies that a stale revision reads the list again and repeats the command once.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Places_StaleRevision_ShouldReadAgainAndRepeatOnce()
	{
		var client = Substitute.For<IPlacesClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Success(ResourceReads.Found(1, new PlacesDocument(null, null, []))),
			Result.Success(ResourceReads.Found(2, new PlacesDocument(null, null, []))));
		client.AddFavouriteAsync(Arg.Any<PlaceDocument>(), 1, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.AddFavouriteAsync(Arg.Any<PlaceDocument>(), 2, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(3)));
		using var store = new ApiPlacesStore(client, clock, notice);

		var result = await store.AddFavouriteAsync("Gym", new GeoPoint(50.85, 4.36), null);

		result.IsSuccess.Should().BeTrue();
		await client.Received(1).AddFavouriteAsync(Arg.Any<PlaceDocument>(), 2, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Vehicle Tests
	/// <summary>
	/// Verifies that a save with a revision the server no longer knows (the copied vehicle restarts at revision 1) reads the vehicle again
	/// and sends the same edit with the new revision, so the user's edit is not lost.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Vehicle_StaleRevision_ShouldReadAgainAndSendTheSameEdit()
	{
		var client = Substitute.For<IVehicleClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Success(ResourceReads.Found(7, new ProfileVehicleSection("Renault", "Zoe", 2020, "Petrol", "Unknown", [], null, null, null, DateTimeOffset.UnixEpoch))),
			Result.Success(ResourceReads.Found(1, new ProfileVehicleSection("Renault", "Zoe", 2020, "Petrol", "Unknown", [], null, null, null, DateTimeOffset.UnixEpoch))));
		client.PutAsync(Arg.Any<ProfileVehicleSection>(), 7, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.PutAsync(Arg.Any<ProfileVehicleSection>(), 1, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(2)));
		using var store = new ApiVehicleStore(client, clock, notice);

		var result = await store.SaveAsync(new VehicleDetails("Tesla", "Model 3", 2022, FuelType.Petrol, EuroNorm.Unknown));

		result.IsSuccess.Should().BeTrue();
		await client.Received(1).PutAsync(Arg.Is<ProfileVehicleSection>(section => string.Equals(section.Make, "Tesla", StringComparison.Ordinal)), 1, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Settings Tests
	/// <summary>
	/// Verifies that the appearance is saved to the server and then served from memory, and that an offline save is refused with the "not saved" message.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Settings_Appearance_ShouldSaveToTheServerAndRefuseOffline()
	{
		var preferences = Substitute.For<IPreferencesClient>();
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success(), Result.Failure(AccountErrors.Network()));
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, "Light")));
		using var store = CreateSettings(Substitute.For<IKeyValueStorage>(), Substitute.For<ICardClient>(), preferences);

		await store.SaveAppearanceAsync(AppearanceMode.Dark);
		var offline = async () => await store.SaveAppearanceAsync(AppearanceMode.Light).ConfigureAwait(false);

		(await store.GetAppearanceAsync()).Should().Be(AppearanceMode.Dark);
		(await offline.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Be(AccountErrors.OfflineNotSaved().Message);
	}

	/// <summary>
	/// Verifies that once the server holds the data, a preference the server has no value for (or cannot be loaded) answers its default and never
	/// the value the phone kept (rule R13).
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Settings_WithoutServerValues_ShouldAnswerTheDefaults()
	{
		var preferences = Substitute.For<IPreferencesClient>();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<PreferencesDocument>(AccountErrors.Network()));
		using var store = CreateSettings(Substitute.For<IKeyValueStorage>(), Substitute.For<ICardClient>(), preferences);

		(await store.GetAppearanceAsync()).Should().Be(AppearanceMode.FollowPhone);
		(await store.GetNavigationAppAsync()).Should().Be(ParkingTracker.Domain.Features.Navigation.ValueObjects.NavigationApp.Waze);
		(await store.GetLayersAsync()).Should().Be(new ParkingTracker.Domain.Features.MapLayers.ValueObjects.LayerSettings());
	}

	/// <summary>
	/// Verifies that the card is checked by the municipality of the reference data before it is sent: an unknown municipality is refused.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Settings_SaveCardWithoutReferenceData_ShouldRefuseAndSendNothing()
	{
		var cards = Substitute.For<ICardClient>();
		using var store = CreateSettings(Substitute.For<IKeyValueStorage>(), cards, Substitute.For<IPreferencesClient>());

		var save = async () => await store.SaveCardAsync(new ParkingCard("nowhere", null, new CardPeriod(null, null), [], [], [])).ConfigureAwait(false);

		await save.Should().ThrowAsync<InvalidOperationException>();
		await cards.DidNotReceiveWithAnyArgs().PutAsync(null!, null);
	}
	#endregion

	#region Failure Text Tests
	/// <summary>
	/// Verifies that a server error says "Server unavailable" where a lost connection says "No connection": on a read of the card, a save of
	/// the places and a save of the vehicle.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Failures_ServerErrorAndLostConnection_ShouldHaveTheirOwnTexts()
	{
		var cards = Substitute.For<ICardClient>();
		cards.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Failure<ResourceRead<CardDocument>>(AccountErrors.Server()),
			Result.Failure<ResourceRead<CardDocument>>(AccountErrors.Network()));
		using var settings = CreateSettings(Substitute.For<IKeyValueStorage>(), cards, Substitute.For<IPreferencesClient>());
		var places = Substitute.For<IPlacesClient>();
		places.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<PlacesDocument>>(AccountErrors.Server()));
		using var placesStore = new ApiPlacesStore(places, clock, notice);
		var vehicles = Substitute.For<IVehicleClient>();
		vehicles.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<ProfileVehicleSection>>(AccountErrors.Network()));
		using var vehicleStore = new ApiVehicleStore(vehicles, clock, notice);

		var serverRead = async () => await settings.GetCardAsync().ConfigureAwait(false);
		var offlineRead = async () => await settings.GetCardAsync().ConfigureAwait(false);
		var placesSaved = await placesStore.SavePlaceAsync(PlaceKind.Home, new GeoPoint(50.84, 4.35), null);
		var vehicleSaved = await vehicleStore.SaveAsync(new VehicleDetails("Renault", "Zoe", 2020, FuelType.Petrol, EuroNorm.Unknown));

		(await serverRead.Should().ThrowAsync<SavedDataUnreadableException>()).Which.Message.Should().Be(AccountErrors.ServerNotLoaded().Message);
		(await offlineRead.Should().ThrowAsync<SavedDataUnreadableException>()).Which.Message.Should().Be(AccountErrors.NotLoaded().Message);
		placesSaved.Error.Code.Should().Be(AccountErrors.ServerNotSavedCode);
		vehicleSaved.Error.Code.Should().Be(AccountErrors.OfflineNotSavedCode);
	}
	#endregion

	#region Flush Tests
	/// <summary>
	/// Verifies that the flush of the settings store writes the pending session.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Settings_Flush_ShouldWriteThePendingSession()
	{
		var sessions = Substitute.For<IParkingSessionClient>();
		sessions.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Failure<ResourceWrite>(AccountErrors.Network()),
			Result.Success(ResourceWrite.Saved(1)));
		sessions.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		var referenceData = Substitute.For<IReferenceData>();
		using var session = new SessionResource(sessions, clock, NullLogger<SessionResource>.Instance);
		using var store = new ApiSettingsStore(Substitute.For<IKeyValueStorage>(), Substitute.For<ICardClient>(), Substitute.For<IPreferencesClient>(), session, referenceData, clock, notice);
		await store.SaveCarAsync(new ParkedCar(new GeoPoint(50.84, 4.35), clock.GetUtcNow(), "x", "y"));
		session.Pending.Should().Be(PendingWrite.Write);

		var flushed = await store.FlushAsync();

		flushed.Should().BeTrue();
		session.Pending.Should().Be(PendingWrite.None);
	}
	#endregion

	#region Reminder Tests
	/// <summary>
	/// Verifies that the reminder of a car parked offline shows after the process restarted and the server never got the car.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Reminder_ParkedOfflineThenRestarted_ShouldShow()
	{
		var offline = Substitute.For<IParkingSessionClient>();
		offline.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceWrite>(AccountErrors.Network()));
		offline.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<ParkingSessionDocument>>(AccountErrors.Network()));
		using var session = new SessionResource(offline, clock, NullLogger<SessionResource>.Instance);
		using var store = CreateSettings(session);
		await store.SaveCarAsync(new ParkedCar(new GeoPoint(50.84, 4.35), clock.GetUtcNow(), "x", "y"));
		var parkedAt = await store.GetSavedCarTimeAsync();

		var empty = Substitute.For<IParkingSessionClient>();
		empty.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		using var restartedSession = new SessionResource(empty, clock, NullLogger<SessionResource>.Instance);
		using var restarted = CreateSettings(restartedSession);

		(await new ReminderAlarmGuard(restarted, clock, NullLogger<ReminderAlarmGuard>.Instance).ShouldShowAsync(parkedAt, ReminderGroup.Timer)).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a timer set on a screen that still shows a car cleared from another phone rings.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Reminder_TimerSetAfterTheCarWasClearedElsewhere_ShouldShow()
	{
		var document = new ParkingSessionDocument(clock.GetUtcNow(), 50.84, 4.35, null, "y", null, null, false, null);
		var sessions = Substitute.For<IParkingSessionClient>();
		sessions.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Success(ResourceReads.Found(3, document)),
			Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		sessions.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		using var session = new SessionResource(sessions, clock, NullLogger<SessionResource>.Instance);
		using var store = CreateSettings(session);
		(await store.GetCarAsync()).Should().NotBeNull();

		await store.SaveTimerAsync(ParkingTimer.StartingAt(60, clock.GetUtcNow()));
		var parkedAt = await store.GetSavedCarTimeAsync();

		parkedAt.Should().BeNull();
		(await new ReminderAlarmGuard(store, clock, NullLogger<ReminderAlarmGuard>.Instance).ShouldShowAsync(parkedAt, ReminderGroup.Timer)).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that after parking, starting a timer and parking again later, the first timer alarm still shows and the first
	/// paid-hours alert does not.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Reminder_ParkedAgainWithATimer_ShouldShowTheTimerReminderOnly()
	{
		var sessions = Substitute.For<IParkingSessionClient>();
		sessions.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		sessions.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));
		using var session = new SessionResource(sessions, clock, NullLogger<SessionResource>.Instance);
		using var store = CreateSettings(session);
		await store.SaveCarAsync(new ParkedCar(new GeoPoint(50.84, 4.35), clock.GetUtcNow(), "x", "y"));
		await store.SaveTimerAsync(ParkingTimer.StartingAt(120, clock.GetUtcNow()));
		var firstParkedAt = await store.GetSavedCarTimeAsync();
		clock.Advance(TimeSpan.FromMinutes(30));
		await store.SaveCarAsync(new ParkedCar(new GeoPoint(50.85, 4.36), clock.GetUtcNow(), "x", "y"));
		var guard = new ReminderAlarmGuard(store, clock, NullLogger<ReminderAlarmGuard>.Instance);

		firstParkedAt.Should().NotBeNull();
		(await guard.ShouldShowAsync(firstParkedAt, ReminderGroup.Timer)).Should().BeTrue();
		(await guard.ShouldShowAsync(firstParkedAt, ReminderGroup.PaidHours)).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the time of a car the server holds is told.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task SavedCarTime_CarOnTheServer_ShouldBeItsTime()
	{
		var document = new ParkingSessionDocument(clock.GetUtcNow(), 50.84, 4.35, null, "y", null, null, false, null);
		var sessions = Substitute.For<IParkingSessionClient>();
		sessions.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(3, document)));
		using var session = new SessionResource(sessions, clock, NullLogger<SessionResource>.Instance);
		using var store = CreateSettings(session);

		(await store.GetSavedCarTimeAsync()).Should().Be(document.ParkedAt);
	}
	#endregion
}
