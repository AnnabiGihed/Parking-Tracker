using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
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
/// Purpose     : Tests the stores that serve the account resources (ADR-0043): the device store answers while the flag is off, reads are held in
///              memory and revalidated, an unreadable value while offline is a temporary failure, and an edit without a network is refused.
/// </summary>
public sealed class ApiStoresTests
{
	#region Fields
	/// <summary>
	/// The client configuration.
	/// </summary>
	private readonly IClientConfigProvider configuration = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The reset notice.
	/// </summary>
	private readonly DeviceDataResetNotice notice = new();
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds the switch over the scripted configuration; the marker of the move is absent.
	/// </summary>
	/// <returns>The switch.</returns>
	private AccountResourcesSwitch Switch() => new(configuration, Substitute.For<IKeyValueStorage>());

	/// <summary>
	/// Builds the settings store over the scripted collaborators.
	/// </summary>
	/// <param name="legacy">The device store.</param>
	/// <param name="cards">The port of the card.</param>
	/// <param name="preferences">The port of the preferences.</param>
	/// <returns>The store.</returns>
	private ApiSettingsStore CreateSettings(ISettingsStore legacy, ICardClient cards, IPreferencesClient preferences)
	{
		var referenceData = Substitute.For<IReferenceData>();
		referenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<ReferenceDataSet>(AccountErrors.ReferenceDataUnavailable()));
		var session = new SessionResource(Substitute.For<IParkingSessionClient>(), clock, NullLogger<SessionResource>.Instance);
		return new ApiSettingsStore(legacy, cards, preferences, session, referenceData, Switch(), clock, notice);
	}
	#endregion

	#region Places Tests
	/// <summary>
	/// Verifies that with the flag off the places come from the device store and the server is not asked.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Places_FlagOff_ShouldUseTheDeviceStore()
	{
		configuration.Current.Returns(ClientConfigSnapshot.Default);
		var legacy = Substitute.For<IPlacesStore>();
		var client = Substitute.For<IPlacesClient>();
		using var store = new ApiPlacesStore(legacy, client, Switch(), clock, notice);

		_ = await store.GetPlacesAsync();

		await legacy.Received(1).GetPlacesAsync(Arg.Any<CancellationToken>());
		await client.DidNotReceiveWithAnyArgs().GetAsync(null);
	}

	/// <summary>
	/// Verifies that places are read once and then served from memory, with home first.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Places_FlagOn_ShouldReadOnceAndServeFromMemory()
	{
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var client = Substitute.For<IPlacesClient>();
		var document = new PlacesDocument(new PlaceDocument(null, 50.84, 4.35, "Rue"), null, [new FavouriteDocument(Guid.NewGuid(), "Gym", 50.85, 4.36, null)]);
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(2, document)));
		using var store = new ApiPlacesStore(Substitute.For<IPlacesStore>(), client, Switch(), clock, notice);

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
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var client = Substitute.For<IPlacesClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<PlacesDocument>>(AccountErrors.Network()));
		using var store = new ApiPlacesStore(Substitute.For<IPlacesStore>(), client, Switch(), clock, notice);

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
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var client = Substitute.For<IPlacesClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(4, new PlacesDocument(null, null, []))));
		client.SetShortcutAsync(true, Arg.Any<PlaceDocument>(), 4, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(5)), Result.Failure<ResourceWrite>(AccountErrors.Network()));
		using var store = new ApiPlacesStore(Substitute.For<IPlacesStore>(), client, Switch(), clock, notice);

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
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var client = Substitute.For<IPlacesClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Success(ResourceReads.Found(1, new PlacesDocument(null, null, []))),
			Result.Success(ResourceReads.Found(2, new PlacesDocument(null, null, []))));
		client.AddFavouriteAsync(Arg.Any<PlaceDocument>(), 1, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.AddFavouriteAsync(Arg.Any<PlaceDocument>(), 2, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(3)));
		using var store = new ApiPlacesStore(Substitute.For<IPlacesStore>(), client, Switch(), clock, notice);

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
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var client = Substitute.For<IVehicleClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Success(ResourceReads.Found(7, new ProfileVehicleSection("Renault", "Zoe", 2020, "Petrol", "Unknown", [], null, null, null, DateTimeOffset.UnixEpoch))),
			Result.Success(ResourceReads.Found(1, new ProfileVehicleSection("Renault", "Zoe", 2020, "Petrol", "Unknown", [], null, null, null, DateTimeOffset.UnixEpoch))));
		client.PutAsync(Arg.Any<ProfileVehicleSection>(), 7, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Stale));
		client.PutAsync(Arg.Any<ProfileVehicleSection>(), 1, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(2)));
		using var store = new ApiVehicleStore(Substitute.For<IVehicleStore>(), client, Switch(), clock, notice);

		var result = await store.SaveAsync(new VehicleDetails("Tesla", "Model 3", 2022, FuelType.Petrol, EuroNorm.Unknown));

		result.IsSuccess.Should().BeTrue();
		await client.Received(1).PutAsync(Arg.Is<ProfileVehicleSection>(section => string.Equals(section.Make, "Tesla", StringComparison.Ordinal)), 1, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Settings Tests
	/// <summary>
	/// Verifies that with the flag off the card and the appearance come from the device store.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Settings_FlagOff_ShouldUseTheDeviceStore()
	{
		configuration.Current.Returns(ClientConfigSnapshot.Default);
		var legacy = Substitute.For<ISettingsStore>();
		var cards = Substitute.For<ICardClient>();
		using var store = CreateSettings(legacy, cards, Substitute.For<IPreferencesClient>());

		_ = await store.GetCardAsync();
		_ = await store.GetAppearanceAsync();

		await legacy.Received(1).GetCardAsync();
		await legacy.Received(1).GetAppearanceAsync();
		await cards.DidNotReceiveWithAnyArgs().GetAsync(null);
	}

	/// <summary>
	/// Verifies that the appearance is saved to the server and then served from memory, and that an offline save is refused with the "not saved" message.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Settings_Appearance_ShouldSaveToTheServerAndRefuseOffline()
	{
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var preferences = Substitute.For<IPreferencesClient>();
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success(), Result.Failure(AccountErrors.Network()));
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, "Light")));
		using var store = CreateSettings(Substitute.For<ISettingsStore>(), Substitute.For<ICardClient>(), preferences);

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
	public async Task Settings_FlagOnWithoutServerValues_ShouldAnswerTheDefaultsAndNeverReadTheDevice()
	{
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var legacy = Substitute.For<ISettingsStore>();
		var preferences = Substitute.For<IPreferencesClient>();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<PreferencesDocument>(AccountErrors.Network()));
		using var store = CreateSettings(legacy, Substitute.For<ICardClient>(), preferences);

		(await store.GetAppearanceAsync()).Should().Be(AppearanceMode.FollowPhone);
		(await store.GetNavigationAppAsync()).Should().Be(ParkingTracker.Domain.Features.Navigation.ValueObjects.NavigationApp.Waze);
		(await store.GetLayersAsync()).Should().Be(new ParkingTracker.Domain.Features.MapLayers.ValueObjects.LayerSettings());

		await legacy.DidNotReceive().GetAppearanceAsync();
		await legacy.DidNotReceive().GetNavigationAppAsync();
		await legacy.DidNotReceive().GetLayersAsync();
	}

	/// <summary>
	/// Verifies that the card is checked by the municipality of the reference data before it is sent: an unknown municipality is refused.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Settings_SaveCardWithoutReferenceData_ShouldRefuseAndSendNothing()
	{
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var cards = Substitute.For<ICardClient>();
		using var store = CreateSettings(Substitute.For<ISettingsStore>(), cards, Substitute.For<IPreferencesClient>());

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
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var cards = Substitute.For<ICardClient>();
		cards.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Failure<ResourceRead<CardDocument>>(AccountErrors.Server()),
			Result.Failure<ResourceRead<CardDocument>>(AccountErrors.Network()));
		using var settings = CreateSettings(Substitute.For<ISettingsStore>(), cards, Substitute.For<IPreferencesClient>());
		var places = Substitute.For<IPlacesClient>();
		places.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<PlacesDocument>>(AccountErrors.Server()));
		using var placesStore = new ApiPlacesStore(Substitute.For<IPlacesStore>(), places, Switch(), clock, notice);
		var vehicles = Substitute.For<IVehicleClient>();
		vehicles.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<ProfileVehicleSection>>(AccountErrors.Network()));
		using var vehicleStore = new ApiVehicleStore(Substitute.For<IVehicleStore>(), vehicles, Switch(), clock, notice);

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

	#region Switch And Flush Tests
	/// <summary>
	/// Verifies that the switch is on with the flag, on with the marker of the move even when the configuration is the default (offline start),
	/// and off with neither.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Switch_FlagOrMarker_ShouldBeOn()
	{
		var preferences = Substitute.For<IKeyValueStorage>();
		configuration.Current.Returns(ClientConfigSnapshot.Default);
		preferences.ReadAsync(AccountMove.MarkerKey).Returns((string?)null, "owner:deleted");
		var gate = new AccountResourcesSwitch(configuration, preferences);

		var neither = await gate.IsOnAsync();
		var marker = await gate.IsOnAsync();
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		preferences.ReadAsync(AccountMove.MarkerKey).Returns((string?)null);
		var flag = await gate.IsOnAsync();

		neither.Should().BeFalse();
		marker.Should().BeTrue();
		flag.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that after the move the stores serve the server even when the client configuration is the default, so that an offline start never
	/// falls back to the emptied device store.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Places_MarkerOfTheMoveWithDefaultConfiguration_ShouldStillUseTheServer()
	{
		configuration.Current.Returns(ClientConfigSnapshot.Default);
		var preferences = Substitute.For<IKeyValueStorage>();
		preferences.ReadAsync(AccountMove.MarkerKey).Returns("owner:deleted");
		var legacy = Substitute.For<IPlacesStore>();
		var client = Substitute.For<IPlacesClient>();
		client.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<PlacesDocument>()));
		using var store = new ApiPlacesStore(legacy, client, new AccountResourcesSwitch(configuration, preferences), clock, notice);

		_ = await store.GetPlacesAsync();

		await legacy.DidNotReceiveWithAnyArgs().GetPlacesAsync();
		await client.Received(1).GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the flush of the settings store writes the pending session when the server holds the data and reports done when it does not.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Settings_Flush_ShouldWriteThePendingSessionOnlyWhenOn()
	{
		var sessions = Substitute.For<IParkingSessionClient>();
		sessions.PutAsync(Arg.Any<ParkingSessionDocument>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(
			Result.Failure<ResourceWrite>(AccountErrors.Network()),
			Result.Success(ResourceWrite.Saved(1)));
		sessions.GetAsync(Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()));
		configuration.Current.Returns(ClientConfigSnapshot.Default with { AccountResources = true });
		var referenceData = Substitute.For<IReferenceData>();
		using var session = new SessionResource(sessions, clock, NullLogger<SessionResource>.Instance);
		using var store = new ApiSettingsStore(Substitute.For<ISettingsStore>(), Substitute.For<ICardClient>(), Substitute.For<IPreferencesClient>(), session, referenceData, Switch(), clock, notice);
		await store.SaveCarAsync(new ParkedCar(new GeoPoint(50.84, 4.35), clock.GetUtcNow(), "x", "y"));
		session.Pending.Should().Be(PendingWrite.Write);

		var flushed = await store.FlushAsync();

		flushed.Should().BeTrue();
		session.Pending.Should().Be(PendingWrite.None);
		configuration.Current.Returns(ClientConfigSnapshot.Default);
		(await store.FlushAsync()).Should().BeTrue();
	}
	#endregion
}
