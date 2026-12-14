using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ProfileSync.Abstractions;
using ParkingTracker.Application.Features.ProfileSync.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.ProfileSync;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the one-time move of the driver's data to the account resources (ADR-0043 section 6): what is written, the read-back, the
///              marker, the separate deletion, and the cases that must never delete (transient failure, refusals, unavailable key).
/// </summary>
public sealed class AccountMoveTests
{
	#region Constants
	/// <summary>
	/// The owner.
	/// </summary>
	private const string Owner = "owner-hash";

	/// <summary>
	/// The home.
	/// </summary>
	private static readonly ProfilePlaceSection Home = new(null, 50.84, 4.35, "Rue", DateTimeOffset.UnixEpoch);

	/// <summary>
	/// The favourite.
	/// </summary>
	private static readonly ProfileFavouritePlace Gym = new("Gym", 50.85, 4.36, null);
	#endregion

	#region Fields
	/// <summary>
	/// The old profile.
	/// </summary>
	private readonly IProfileLocalStore local = Substitute.For<IProfileLocalStore>();

	/// <summary>
	/// The old settings.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The port of the card.
	/// </summary>
	private readonly ICardClient cards = Substitute.For<ICardClient>();

	/// <summary>
	/// The port of the vehicle.
	/// </summary>
	private readonly IVehicleClient vehicles = Substitute.For<IVehicleClient>();

	/// <summary>
	/// The port of the places.
	/// </summary>
	private readonly IPlacesClient places = Substitute.For<IPlacesClient>();

	/// <summary>
	/// The port of the session.
	/// </summary>
	private readonly IParkingSessionClient sessions = Substitute.For<IParkingSessionClient>();

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IKeyValueStorage preferences = Substitute.For<IKeyValueStorage>();

	/// <summary>
	/// Tells the stores to forget what they hold.
	/// </summary>
	private readonly DeviceDataResetNotice resetNotice = new();

	/// <summary>
	/// The preferences of the account on the server.
	/// </summary>
	private readonly IPreferencesClient accountPreferences = Substitute.For<IPreferencesClient>();

	/// <summary>
	/// The remover of the local copy.
	/// </summary>
	private readonly ILocalDataRemover remover = Substitute.For<ILocalDataRemover>();

	/// <summary>
	/// The stored values of the preferences.
	/// </summary>
	private readonly Dictionary<string, string> stored = new(StringComparer.Ordinal);
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that dirty home and favourites are written, read back, marked as moved, and only then deleted.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_DirtyPlaces_ShouldWriteVerifyMarkAndDelete()
	{
		var move = Create(Snapshot(dirty: true, home: Home, favourites: [Gym]));
		var server = new PlacesDocument(new PlaceDocument(null, 50.84, 4.35, "Rue"), null, [new FavouriteDocument(Guid.NewGuid(), "Gym", 50.85, 4.36, null)]);
		places.GetAsync(null, Arg.Any<CancellationToken>()).Returns(
			Result.Success(ResourceReads.NotFound<PlacesDocument>()),
			Result.Success(ResourceReads.Found(2, server)));
		places.SetShortcutAsync(true, Arg.Any<PlaceDocument>(), 0, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));
		places.AddFavouriteAsync(Arg.Any<PlaceDocument>(), 1, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(2)));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Synced);
		stored[AccountMove.MarkerKey].Should().Be($"{Owner}:deleted");
		await remover.Received(1).RemoveAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that data that is not dirty is not uploaded: the server already holds it.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_NotDirty_ShouldUploadNothing()
	{
		var move = Create(Snapshot(dirty: false, home: Home, favourites: [Gym], baseRevision: 4));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Synced);
		await places.DidNotReceiveWithAnyArgs().SetShortcutAsync(true, null!, 0);
		await places.DidNotReceiveWithAnyArgs().AddFavouriteAsync(null!, 0);
	}

	/// <summary>
	/// Verifies that a favourite the server holds already (same label, about a metre) is not added again.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_FavouriteAlreadyOnServer_ShouldNotDoubleIt()
	{
		var move = Create(Snapshot(dirty: true, favourites: [Gym]));
		var server = new PlacesDocument(null, null, [new FavouriteDocument(Guid.NewGuid(), "Gym", 50.85, 4.36, null)]);
		places.GetAsync(null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(3, server)));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		_ = await move.RunAsync(Owner);

		await places.DidNotReceiveWithAnyArgs().AddFavouriteAsync(null!, 0);
	}

	/// <summary>
	/// Verifies that a transient failure deletes nothing, writes no marker and reports offline.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_NetworkFailure_ShouldDeleteNothing()
	{
		var move = Create(Snapshot(dirty: true, home: Home));
		places.GetAsync(null, Arg.Any<CancellationToken>()).Returns(Result.Failure<ResourceRead<PlacesDocument>>(AccountErrors.Network()));

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Offline);
		stored.Should().NotContainKey(AccountMove.MarkerKey);
		await remover.DidNotReceiveWithAnyArgs().RemoveAsync();
	}

	/// <summary>
	/// Verifies that after three refused runs the move stops, shows an error and keeps the local data.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_RefusedThreeTimes_ShouldStopAndKeepTheLocalData()
	{
		var move = Create(Snapshot(dirty: true, home: Home));
		places.GetAsync(null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<PlacesDocument>()));
		places.SetShortcutAsync(true, Arg.Any<PlaceDocument>(), 0, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Rejected(400)));

		for (var run = 0; run < AccountMove.MaximumPermanentTries + 1; run++)
		{
			(await move.RunAsync(Owner)).Should().Be(ProfileSyncState.Error);
		}

		await places.Received(AccountMove.MaximumPermanentTries).SetShortcutAsync(true, Arg.Any<PlaceDocument>(), 0, Arg.Any<CancellationToken>());
		await remover.DidNotReceiveWithAnyArgs().RemoveAsync();
	}

	/// <summary>
	/// Verifies that a read-back that does not match is a transient failure and deletes nothing.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_ReadBackMismatch_ShouldNotDelete()
	{
		var move = Create(Snapshot(dirty: true, home: Home));
		places.GetAsync(null, Arg.Any<CancellationToken>()).Returns(
			Result.Success(ResourceReads.NotFound<PlacesDocument>()),
			Result.Success(ResourceReads.Found(1, new PlacesDocument(null, null, []))));
		places.SetShortcutAsync(true, Arg.Any<PlaceDocument>(), 0, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Offline);
		await remover.DidNotReceiveWithAnyArgs().RemoveAsync();
	}

	/// <summary>
	/// Verifies that a key that is lost leaves nothing to move: nothing is uploaded and the local copy is deleted.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_KeyLost_ShouldUploadNothingAndDelete()
	{
		var move = Create(null);
		local.ReadAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<ProfileSnapshot>(DeviceDataErrors.KeyLost));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Synced);
		await places.DidNotReceiveWithAnyArgs().GetAsync(null);
	}

	/// <summary>
	/// Verifies that the appearance, the navigation app and the layers kept on the phone are sent, read back, and only then deleted, even when
	/// the key of the database is lost.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_LocalPreferences_ShouldUploadThemReadThemBackAndDelete()
	{
		var move = Create(null);
		var raised = 0;
		resetNotice.StaleRowsRemoved += (_, _) => raised++;
		local.ReadAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<ProfileSnapshot>(DeviceDataErrors.KeyLost));
		stored[SettingsJson.AppearanceKey] = "dark";
		stored[SettingsJson.NavigationAppKey] = "gmaps";
		stored[SettingsJson.LayersKey] = "{\"streets\":false,\"spaces\":true,\"works\":true,\"carparks\":true,\"chargers\":true}";
		accountPreferences.GetAsync(Arg.Any<CancellationToken>()).Returns(
			Result.Success(new PreferencesDocument("fr")),
			Result.Success(new PreferencesDocument("fr", "Dark", "GoogleMaps", new MapLayersDocument(false, true, true, true, true))));
		accountPreferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Synced);
		await accountPreferences.Received(1).SaveAsync(
			Arg.Is<PreferencesDocument>(document => document.Appearance == "Dark" && document.NavigationApp == "GoogleMaps" && document.MapLayers == new MapLayersDocument(false, true, true, true, true)),
			Arg.Any<CancellationToken>());
		await remover.Received(1).RemoveAsync(Arg.Any<CancellationToken>());
		raised.Should().Be(1, "the settings store must read the moved preferences again");
	}

	/// <summary>
	/// Verifies that a field the server already holds is not overwritten by the phone, and that nothing is sent when the server holds all of them.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_ServerAlreadyHoldsThePreferences_ShouldSendNothing()
	{
		var move = Create(null);
		local.ReadAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<ProfileSnapshot>(DeviceDataErrors.KeyLost));
		stored[SettingsJson.AppearanceKey] = "dark";
		stored[SettingsJson.NavigationAppKey] = "gmaps";
		accountPreferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, "Light", "Waze")));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Synced);
		await accountPreferences.DidNotReceiveWithAnyArgs().SaveAsync(null!);
	}

	/// <summary>
	/// Verifies that a preference that cannot be sent keeps the local copy: the move waits and deletes nothing.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_PreferencesCannotBeSent_ShouldWaitAndDeleteNothing()
	{
		var move = Create(null);
		stored[SettingsJson.AppearanceKey] = "dark";
		accountPreferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null)));
		accountPreferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(AccountErrors.Network()));

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Offline);
		await remover.DidNotReceiveWithAnyArgs().RemoveAsync();
		stored.Should().NotContainKey(AccountMove.MarkerKey);
	}

	/// <summary>
	/// Verifies that a key that is not available yet waits and deletes nothing.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_KeyUnavailable_ShouldWait()
	{
		var move = Create(null);
		local.ReadAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<ProfileSnapshot>(DeviceDataErrors.KeyUnavailable));

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Offline);
		await remover.DidNotReceiveWithAnyArgs().RemoveAsync();
	}

	/// <summary>
	/// Verifies that a local store that cannot be read for any other reason than a lost key (a newer schema, a failed step, a database error)
	/// waits and deletes nothing, so that the local data is never deleted unread.
	/// </summary>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData("DeviceData.Schema.NewerThanApp")]
	[InlineData("DeviceData.Schema.StepFailed")]
	[InlineData("DeviceData.Read.Failed")]
	public async Task RunAsync_UnreadableForAnotherReason_ShouldWaitAndDeleteNothing(string code)
	{
		var move = Create(null);
		local.ReadAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<ProfileSnapshot>(new Error(code, "The store could not be read.")));

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Offline);
		await remover.DidNotReceiveWithAnyArgs().RemoveAsync();
		await places.DidNotReceiveWithAnyArgs().GetAsync(null);
	}

	/// <summary>
	/// Verifies that after the move marker the deletion is repeated without reading or writing again, and that a deleted marker ends everything.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_MarkedMoved_ShouldOnlyRepeatTheDeletion()
	{
		var move = Create(null);
		stored[AccountMove.MarkerKey] = $"{Owner}:moved";
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(false, true);

		(await move.RunAsync(Owner)).Should().Be(ProfileSyncState.Error);
		(await move.RunAsync(Owner)).Should().Be(ProfileSyncState.Synced);
		(await move.RunAsync(Owner)).Should().Be(ProfileSyncState.Synced);

		await remover.Received(2).RemoveAsync(Arg.Any<CancellationToken>());
		await local.DidNotReceiveWithAnyArgs().ReadAsync();
	}

	/// <summary>
	/// Verifies that a card and a vehicle that the phone cleared on purpose (a cleared marker newer than the last change) are deleted on the server.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_ClearedCardAndVehicle_ShouldDeleteThemOnTheServer()
	{
		var clearedAt = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
		var move = Create(Snapshot(dirty: true, cleared: new ProfileClearedSections(null, null, clearedAt, clearedAt)));
		cards.GetAsync(null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(7, new CardDocument("ixelles", null, null, null, [], [], [], null, null))));
		vehicles.GetAsync(null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(3, new ProfileVehicleSection("Renault", "Zoe", 2020, "Petrol", "Unknown", [], null, null, null, DateTimeOffset.UnixEpoch))));
		cards.DeleteAsync(7, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(0)));
		vehicles.DeleteAsync(3, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(0)));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Synced);
		await cards.Received(1).DeleteAsync(7, Arg.Any<CancellationToken>());
		await vehicles.Received(1).DeleteAsync(3, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a cleared home is cleared on the server with the revision of the list, and that the work, which was not cleared, is left.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_ClearedHome_ShouldClearOnlyTheHomeOnTheServer()
	{
		var clearedAt = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
		var move = Create(Snapshot(dirty: true, cleared: new ProfileClearedSections(clearedAt, null, null, null)));
		var server = new PlacesDocument(new PlaceDocument(null, 50.84, 4.35, null), new PlaceDocument(null, 50.85, 4.36, null), []);
		places.GetAsync(null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.Found(5, server)));
		places.ClearShortcutAsync(true, 5, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(6)));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		_ = await move.RunAsync(Owner);

		await places.Received(1).ClearShortcutAsync(true, 5, Arg.Any<CancellationToken>());
		await places.DidNotReceive().ClearShortcutAsync(false, Arg.Any<long>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that nothing is deleted on the server when the clear is older than the last change of the section, when the server holds no copy,
	/// or when the phone did not change since the last sync.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_ClearOlderThanTheChangeOrNoCopyOrNotDirty_ShouldDeleteNothing()
	{
		var changedAt = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
		var clearedAt = changedAt.AddHours(-1);
		var older = Create(Snapshot(dirty: true, cleared: new ProfileClearedSections(null, null, null, clearedAt), times: new SectionTimes(null, null, null, null, changedAt)));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);
		_ = await older.RunAsync(Owner);
		stored.Clear();
		var noCopy = Create(Snapshot(dirty: true, cleared: new ProfileClearedSections(null, null, null, changedAt)));
		cards.GetAsync(null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceReads.NotFound<CardDocument>()));
		_ = await noCopy.RunAsync(Owner);
		stored.Clear();
		var clean = Create(Snapshot(dirty: false, baseRevision: 3, cleared: new ProfileClearedSections(null, null, null, changedAt)));
		_ = await clean.RunAsync(Owner);

		await cards.DidNotReceiveWithAnyArgs().DeleteAsync(0);
	}

	/// <summary>
	/// Verifies that a parked car is created with <c>If-None-Match: *</c> and read back, and that a newer car on the server is kept.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RunAsync_ParkedCar_ShouldBeCreatedAndReadBack()
	{
		var move = Create(Snapshot(dirty: false, baseRevision: 1));
		var parked = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
		settings.GetCarAsync().Returns(new ParkedCar(new GeoPoint(50.84, 4.35), parked, "Allowed", "Rue"));
		var document = new ParkingSessionDocument(parked, 50.84, 4.35, null, "Rue", null, null);
		sessions.GetAsync(null, Arg.Any<CancellationToken>()).Returns(
			Result.Success(ResourceReads.NotFound<ParkingSessionDocument>()),
			Result.Success(ResourceReads.Found(1, document)));
		sessions.PutAsync(Arg.Any<ParkingSessionDocument>(), null, Arg.Any<CancellationToken>()).Returns(Result.Success(ResourceWrite.Saved(1)));
		remover.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);

		var state = await move.RunAsync(Owner);

		state.Should().Be(ProfileSyncState.Synced);
		await sessions.Received(1).PutAsync(Arg.Is<ParkingSessionDocument>(sent => sent.ParkedAt == parked), null, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds the move over the scripted collaborators and the old profile.
	/// </summary>
	/// <param name="snapshot">The old profile, or <see langword="null"/> when the test scripts the read itself.</param>
	/// <returns>The move.</returns>
	private AccountMove Create(ProfileSnapshot? snapshot)
	{
		if (snapshot is not null)
		{
			local.ReadAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(snapshot));
		}

		preferences.ReadAsync(Arg.Any<string>()).Returns(call => stored.GetValueOrDefault(call.Arg<string>()));
		preferences.WriteAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(call =>
		{
			stored[call.ArgAt<string>(0)] = call.ArgAt<string>(1);
			return Task.CompletedTask;
		});
		return new AccountMove(local, settings, cards, vehicles, places, sessions, preferences, accountPreferences, remover, resetNotice, NullLogger<AccountMove>.Instance);
	}

	/// <summary>
	/// Builds the old profile.
	/// </summary>
	/// <param name="dirty">Whether the phone changed it since the last sync.</param>
	/// <param name="home">The home.</param>
	/// <param name="favourites">The favourites.</param>
	/// <param name="baseRevision">The base revision.</param>
	/// <param name="cleared">The sections the phone cleared on purpose.</param>
	/// <param name="times">When the sections last changed.</param>
	/// <returns>The snapshot.</returns>
	private static ProfileSnapshot Snapshot(bool dirty, ProfilePlaceSection? home = null, IReadOnlyList<ProfileFavouritePlace>? favourites = null, long? baseRevision = null, ProfileClearedSections? cleared = null, SectionTimes? times = null)
	{
		var document = new ProfileDocument(ProfileDocument.SupportedSchemaVersion, home, null, new ProfileFavouritesSection(DateTimeOffset.UnixEpoch, favourites ?? []), null, null, cleared);
		return new ProfileSnapshot(document, new SyncState(baseRevision, dirty, times ?? new SectionTimes(null, null, null, null, null)));
	}
	#endregion
}
