using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.SavedPlaces.Aggregates;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.Menu;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.ProfileSync;
using ParkingTracker.ViewModels.Features.Vehicles;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Menu;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="MenuViewModel"/>: the text under Home, Work, the favourite places and the parking card, and the screens its entries open.
/// </summary>
public sealed class MenuViewModelTests
{
	#region Static Instances
	/// <summary>
	/// The account the API returns.
	/// </summary>
	private static readonly MeResponse Me = new(Guid.Parse("0f3c2a1b-8d4e-4f60-9a7b-123456789abc"), new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 17), 2);
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds the account sheet over substitutes; Google sign-in is available when asked.
	/// </summary>
	/// <param name="ui">The fixture that holds the toast.</param>
	/// <param name="signInAvailable">Whether the build can sign in with Google.</param>
	/// <returns>The account view model.</returns>
	private static AccountViewModel Account(UiFixture ui, bool signInAvailable = false)
	{
		var google = Substitute.For<IGoogleSignIn>();
		google.IsAvailable.Returns(signInAvailable);
		return ui.CreateAccount(Substitute.For<ISessionClient>(), google);
	}

	/// <summary>
	/// A point in the centre of Brussels.
	/// </summary>
	private static readonly GeoPoint Centre = new(50.8503, 4.3517);

	/// <summary>
	/// Builds the menu over a places store that holds the given places.
	/// </summary>
	/// <param name="ui">The fixture that holds the card and the other view models.</param>
	/// <param name="saved">The places the store holds.</param>
	/// <returns>The menu, the places view model it reads, the picker and the list of favourites it opens.</returns>
	private static async Task<(MenuViewModel Menu, PlacesViewModel Places, PlacePickerViewModel Picker, FavouritesViewModel Favourites)> ArrangeAsync(UiFixture ui, params PlaceShortcut[] saved)
	{
		var store = Substitute.For<IPlacesStore>();
		store.GetPlacesAsync(Arg.Any<CancellationToken>()).Returns(saved);
		var places = new PlacesViewModel(store, ui.Spot, ui.Toast);
		await places.LoadAsync().ConfigureAwait(false);
		var picker = new PlacePickerViewModel(store, ui.Sender, ui.Spot, places, ui.Toast);
		var favourites = new FavouritesViewModel(places, picker);
		var vehicle = new VehicleViewModel(Substitute.For<IVehicleStore>(), ui.Toast, ui.Clock);
		return (new MenuViewModel(places, picker, favourites, vehicle, ui.Card, Account(ui), ui.Sync), places, picker, favourites);
	}

	/// <summary>
	/// Builds a menu in a build that can sign in, over a session client that is signed in or not.
	/// </summary>
	/// <param name="ui">The fixture that holds the card and the toast.</param>
	/// <param name="client">The session client.</param>
	/// <param name="signInAvailable">Whether the build can sign in with Google.</param>
	/// <returns>The menu and the account view model it reads.</returns>
	private static async Task<(MenuViewModel Menu, AccountViewModel Account)> ArrangeAccountAsync(UiFixture ui, ISessionClient client, bool signInAvailable = true)
	{
		var (_, places, picker, favourites) = await ArrangeAsync(ui).ConfigureAwait(false);
		var google = Substitute.For<IGoogleSignIn>();
		google.IsAvailable.Returns(signInAvailable);
		var account = ui.CreateAccount(client, google);
		var menu = new MenuViewModel(places, picker, favourites, new VehicleViewModel(Substitute.For<IVehicleStore>(), ui.Toast, ui.Clock), ui.Card, account, ui.Sync);
		return (menu, account);
	}

	/// <summary>
	/// Builds a session client that is signed in or not and returns the account.
	/// </summary>
	/// <param name="signedIn">Whether the phone holds a session.</param>
	/// <returns>The client.</returns>
	private static ISessionClient Client(bool signedIn)
	{
		var client = Substitute.For<ISessionClient>();
		client.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(signedIn);
		client.GetMeAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Me));
		client.SignOutAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		return client;
	}
	#endregion

	#region Text Tests
	/// <summary>
	/// Verifies that a card that expires soon shows the pill and the warning under the parking card, and flags it as a warning.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CardText_CardExpiresSoon_ShouldAddTheWarningToThePill()
	{
		using var ui = new UiFixture();
		ui.Settings.GetCardAsync().Returns(new ParkingCard("bruxelles", "louise", new CardPeriod(null, DateOnly.FromDateTime(ui.Clock.GetLocalNow().DateTime).AddDays(10)), [], [], []));
		var (menu, _, _, _) = await ArrangeAsync(ui);
		await ui.Card.RefreshLineAsync();

		menu.IsCardWarning.Should().BeTrue();
		menu.CardText.Should().StartWith(ui.Card.Line.Pill).And.Contain("Expires in 10 day(s)");
	}

	/// <summary>
	/// Verifies that a card with plenty of validity shows the pill alone and no warning.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CardText_CardValidForLong_ShouldShowThePillAlone()
	{
		using var ui = new UiFixture();
		ui.Settings.GetCardAsync().Returns(new ParkingCard("bruxelles", "louise", new CardPeriod(null, DateOnly.FromDateTime(ui.Clock.GetLocalNow().DateTime).AddDays(300)), [], [], []));
		var (menu, _, _, _) = await ArrangeAsync(ui);
		await ui.Card.RefreshLineAsync();

		menu.IsCardWarning.Should().BeFalse();
		menu.CardText.Should().Be(ui.Card.Line.Pill);
	}

	/// <summary>
	/// Verifies that places and card that are not set read "Not set".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Texts_NothingSaved_ShouldReadNotSet()
	{
		using var ui = new UiFixture();
		var (menu, _, _, _) = await ArrangeAsync(ui);

		menu.HomeText.Should().Be("Not set");
		menu.WorkText.Should().Be("Not set");
		menu.CardText.Should().Be(MenuViewModel.NoCardText);
		menu.VehicleText.Should().Be("Not set");
	}

	/// <summary>
	/// Verifies that a saved place shows its address, and a place saved from the map shows that instead of an empty line.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Texts_PlacesSaved_ShouldShowTheAddressOrWhereItCameFrom()
	{
		using var ui = new UiFixture();

		var (menu, _, _, _) = await ArrangeAsync(ui, new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Home, "Home", Centre, "Grand-Place 1"), new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Work, "Work", Centre, string.Empty));

		menu.HomeText.Should().Be("Grand-Place 1");
		menu.WorkText.Should().Be("Saved from the map");
	}

	/// <summary>
	/// Verifies that a change of the places is passed on, so that an open menu renders again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Changed_PlacesChange_ShouldBeRaised()
	{
		using var ui = new UiFixture();
		var (menu, places, _, _) = await ArrangeAsync(ui);
		var raised = 0;
		menu.Changed += (_, _) => raised++;

		await places.LoadAsync();

		raised.Should().BeGreaterThan(0);
	}
	#endregion

	#region Open Tests
	/// <summary>
	/// Verifies that the Work entry opens the map picker for Work.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenPlace_Work_ShouldOpenTheMapPickerForWork()
	{
		using var ui = new UiFixture();
		var (menu, _, picker, _) = await ArrangeAsync(ui);

		menu.OpenPlace(PlaceKind.Work);

		picker.IsActive.Should().BeTrue();
		picker.Kind.Should().Be(PlaceKind.Work);
	}

	/// <summary>
	/// Verifies that the card entry opens the card dialog.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenCardAsync_ShouldOpenTheCardDialog()
	{
		using var ui = new UiFixture();
		var (menu, _, _, _) = await ArrangeAsync(ui);

		await menu.OpenCardAsync();

		ui.Card.IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the favourite places entry shows how many are saved and opens the list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Favourites_ShouldShowTheCountAndOpenTheList()
	{
		using var ui = new UiFixture();
		var (empty, _, _, _) = await ArrangeAsync(ui);
		var (menu, _, _, favourites) = await ArrangeAsync(ui, new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Favourite, "Bakery", Centre, "Rue 1"), new PlaceShortcut(SavedPlaceId.New(), PlaceKind.Favourite, "Park", Centre, string.Empty));

		menu.OpenFavourites();

		empty.FavouritesText.Should().Be("None yet");
		menu.FavouritesText.Should().Be("2 saved");
		favourites.IsOpen.Should().BeTrue();
	}
	#endregion

	#region Account Section Tests
	/// <summary>
	/// Verifies that the account entry is offered only when the build can sign in with Google, and that it opens the account sheet.
	/// </summary>
	/// <param name="available">Whether the build can sign in with Google.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task IsAccountVisible_ShouldFollowTheAvailabilityOfGoogleSignIn(bool available)
	{
		using var ui = new UiFixture();
		var (menu, account) = await ArrangeAccountAsync(ui, Client(signedIn: false), available);

		menu.IsAccountVisible.Should().Be(available);
		await menu.OpenAccountAsync();
		account.IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies the texts of the signed-out menu: the sign-in line and the label "On this phone only".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Texts_SignedOut_ShouldOfferSignInAndSayOnThisPhoneOnly()
	{
		using var ui = new UiFixture();
		var (menu, _) = await ArrangeAccountAsync(ui, Client(signedIn: false));

		await menu.RefreshAccountAsync();

		menu.IsSignedIn.Should().BeFalse();
		menu.AccountTitle.Should().Be("Sign in");
		menu.AccountText.Should().Be("Keep your data with your Google account");
		menu.SectionLabel.Should().Be("On this phone only");
	}

	/// <summary>
	/// Verifies the texts of the signed-in menu: the account line with the short id and the label "Saved with your account".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Texts_SignedIn_ShouldShowTheShortIdAndSayAccount()
	{
		using var ui = new UiFixture();
		var (menu, _) = await ArrangeAccountAsync(ui, Client(signedIn: true));

		await menu.RefreshAccountAsync();

		menu.IsSignedIn.Should().BeTrue();
		menu.AccountTitle.Should().Be("Account");
		menu.AccountText.Should().Be("Signed in · 0f3c2a1b");
		menu.SectionLabel.Should().Be("Saved with your account");
	}

	/// <summary>
	/// Verifies that without sign-in in the build the menu never reads the session and says "On this phone only".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Texts_SignInNotAvailable_ShouldNotReadTheSession()
	{
		using var ui = new UiFixture();
		var client = Client(signedIn: true);
		var (menu, _) = await ArrangeAccountAsync(ui, client, signInAvailable: false);

		await menu.RefreshAccountAsync();

		menu.IsSignedIn.Should().BeFalse();
		menu.SectionLabel.Should().Be("On this phone only");
		await client.DidNotReceive().IsSignedInAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that Sign out calls the client and the menu is signed out, raising a change.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignOutAsync_ShouldCallTheClientAndSwitchToSignedOut()
	{
		using var ui = new UiFixture();
		var client = Client(signedIn: true);
		var (menu, _) = await ArrangeAccountAsync(ui, client);
		await menu.RefreshAccountAsync();
		var raised = 0;
		menu.Changed += (_, _) => raised++;

		await menu.SignOutAsync();

		await client.Received(1).SignOutAsync(Arg.Any<CancellationToken>());
		menu.IsSignedIn.Should().BeFalse();
		menu.AccountTitle.Should().Be("Sign in");
		raised.Should().BeGreaterThan(0);
	}

	/// <summary>
	/// Verifies that a sign-out that fails keeps the menu signed in and exposes the reason, whether the client refuses or the secure storage fails.
	/// </summary>
	/// <param name="storageFails"><see langword="true"/> when the secure storage throws, <see langword="false"/> when the client returns a failure.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SignOutAsync_Fails_ShouldStaySignedInAndExposeTheReason(bool storageFails)
	{
		using var ui = new UiFixture();
		var client = Client(signedIn: true);
		if (storageFails)
		{
			client.SignOutAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new IOException());
		}
		else
		{
			client.SignOutAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(AccountErrors.Network()));
		}

		var (menu, _) = await ArrangeAccountAsync(ui, client);
		await menu.RefreshAccountAsync();

		await menu.SignOutAsync();

		menu.IsSignedIn.Should().BeTrue();
		menu.AccountError.Should().NotBeNullOrEmpty();
	}

	/// <summary>
	/// Verifies that Delete account opens the sheet at the confirmation and does not delete.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenAccountToDeleteAsync_ShouldOpenTheSheetAtTheConfirmation()
	{
		using var ui = new UiFixture();
		var client = Client(signedIn: true);
		var (menu, account) = await ArrangeAccountAsync(ui, client);

		await menu.OpenAccountToDeleteAsync();

		account.IsOpen.Should().BeTrue();
		account.IsConfirmingDelete.Should().BeTrue();
		await client.DidNotReceive().DeleteAccountAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Constructor Tests
	/// <summary>
	/// Verifies that a missing dependency is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Constructor_NullArguments_ShouldThrowArgumentNullException()
	{
		using var ui = new UiFixture();
		var (_, places, picker, favourites) = await ArrangeAsync(ui);

		var vehicle = new VehicleViewModel(Substitute.For<IVehicleStore>(), ui.Toast, ui.Clock);
		var noPlaces = () => new MenuViewModel(null!, picker, favourites, vehicle, ui.Card, Account(ui), ui.Sync); // null on purpose: proves the guard clause rejects it
		var noPicker = () => new MenuViewModel(places, null!, favourites, vehicle, ui.Card, Account(ui), ui.Sync); // null on purpose: proves the guard clause rejects it
		var noFavourites = () => new MenuViewModel(places, picker, null!, vehicle, ui.Card, Account(ui), ui.Sync); // null on purpose: proves the guard clause rejects it
		var noVehicle = () => new MenuViewModel(places, picker, favourites, null!, ui.Card, Account(ui), ui.Sync); // null on purpose: proves the guard clause rejects it
		var noCard = () => new MenuViewModel(places, picker, favourites, vehicle, null!, Account(ui), ui.Sync); // null on purpose: proves the guard clause rejects it

		var noAccount = () => new MenuViewModel(places, picker, favourites, vehicle, ui.Card, null!, ui.Sync); // null on purpose: proves the guard clause rejects it
		var noSync = () => new MenuViewModel(places, picker, favourites, vehicle, ui.Card, Account(ui), null!); // null on purpose: proves the guard clause rejects it

		noPlaces.Should().Throw<ArgumentNullException>();
		noPicker.Should().Throw<ArgumentNullException>();
		noFavourites.Should().Throw<ArgumentNullException>();
		noVehicle.Should().Throw<ArgumentNullException>();
		noCard.Should().Throw<ArgumentNullException>();
		noAccount.Should().Throw<ArgumentNullException>();
		noSync.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Sync Line Tests
	/// <summary>
	/// Verifies that the sync line follows the state of the sync: saved, saving (pending or syncing), waiting for the network, not saved.
	/// </summary>
	/// <param name="state">The state of the sync.</param>
	/// <param name="expected">The text of the line.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(ProfileSyncState.Synced, "Saved to your account")]
	[InlineData(ProfileSyncState.Pending, "Saving…")]
	[InlineData(ProfileSyncState.Syncing, "Saving…")]
	[InlineData(ProfileSyncState.Offline, "Waiting for network")]
	[InlineData(ProfileSyncState.Error, "Not saved, try later")]
	public async Task SyncText_ShouldFollowTheSyncState(ProfileSyncState state, string expected)
	{
		using var ui = new UiFixture();
		var (menu, _) = await ArrangeAccountAsync(ui, Client(signedIn: true));
		ui.Sync.State.Returns(state);

		menu.SyncText.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the line is shown only for a signed-in user whose data is known to belong to the account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsSyncVisible_ShouldNeedASignedInVerifiedOwner()
	{
		using var ui = new UiFixture();
		var (signedOut, _) = await ArrangeAccountAsync(ui, Client(signedIn: false));
		await signedOut.RefreshAccountAsync();
		using var uiSignedIn = new UiFixture();
		uiSignedIn.Owner.GetAccountHashAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(DeviceOwnerHash.Of(Me.AccountId)));
		var (verified, _) = await ArrangeAccountAsync(uiSignedIn, Client(signedIn: true));
		using var uiOther = new UiFixture();
		uiOther.Owner.GetAccountHashAsync(Arg.Any<CancellationToken>()).Returns(Result.Success("other"));
		var (other, _) = await ArrangeAccountAsync(uiOther, Client(signedIn: true));

		await verified.RefreshAccountAsync();
		await other.RefreshAccountAsync();

		signedOut.IsSyncVisible.Should().BeFalse();
		verified.IsSyncVisible.Should().BeTrue();
		other.IsSyncVisible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a change of the sync state is passed on, so that an open menu renders again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SyncChanged_ShouldRaiseChanged()
	{
		using var ui = new UiFixture();
		var (menu, _) = await ArrangeAccountAsync(ui, Client(signedIn: true));
		var raised = 0;
		menu.Changed += (_, _) => raised++;

		ui.Sync.Changed += Raise.Event();

		raised.Should().Be(1);
	}
	#endregion
}
