using NSubstitute;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.ViewModels.Features.Payment;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Navigation;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Payment;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : Unit tests for <see cref="PayAppsViewModel"/>: the payment application opens first, then its store page, then its
///              website; a failure of all three is told; and the plate of the vehicle, or else of the card, can be copied.
/// </summary>
public sealed class PayAppsViewModelTests : IDisposable
{
	#region Constants
	/// <summary>
	/// The plate of the saved vehicle in the tests.
	/// </summary>
	private const string VehiclePlate = "1ABC234";

	/// <summary>
	/// The plate of the saved card in the tests.
	/// </summary>
	private const string CardPlate = "1XYZ789";
	#endregion

	#region Fields
	/// <summary>
	/// The view models and the substitutes of the ports.
	/// </summary>
	private readonly UiFixture fixture = new();

	/// <summary>
	/// The substitute for the clipboard, which does not confirm a copy by itself until a test says otherwise.
	/// </summary>
	private readonly ISensitiveClipboard clipboard = Substitute.For<ISensitiveClipboard>();

	/// <summary>
	/// The offer of the timer that follows an opened application.
	/// </summary>
	private readonly TimerOfferViewModel offer;

	/// <summary>
	/// The view model under test.
	/// </summary>
	private readonly PayAppsViewModel viewModel;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PayAppsViewModelTests"/> class.
	/// </summary>
	public PayAppsViewModelTests()
	{
		offer = fixture.TimerOffer;
		viewModel = new PayAppsViewModel(fixture.Launcher, clipboard, fixture.VehicleStore, fixture.Settings, fixture.Toast, offer);
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Gets the payment application the tests open.
	/// </summary>
	private static PayApp App => NavigationLinks.PayApps[0];

	/// <inheritdoc />
	public void Dispose() => fixture.Dispose();

	/// <summary>
	/// Saves a vehicle with a plate.
	/// </summary>
	/// <param name="plate">The plate, or <see langword="null"/> for a vehicle without one.</param>
	private void SaveVehicle(string? plate)
	{
		fixture.VehicleStore.GetAsync(Arg.Any<CancellationToken>()).Returns(new VehicleDetails("tesla", null, 2022, FuelType.Electric, EuroNorm.Unknown, null, plate));
	}

	/// <summary>
	/// Saves a card with a plate.
	/// </summary>
	private void SaveCard()
	{
		fixture.Settings.GetCardAsync().Returns(new ParkingCard("ixelles", null, new CardPeriod(null, null), [], [], [], null, CardPlate));
	}
	#endregion

	#region Open Tests
	/// <summary>
	/// Verifies that an installed application opens itself, without its store page or website, and that the return offers the timer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenAsync_AppInstalled_ShouldOpenOnlyTheAppAndOfferTheTimerOnReturn()
	{
		fixture.Launcher.OpenAppAsync(App.PackageName, Arg.Any<CancellationToken>()).Returns(true);

		await viewModel.OpenAsync(App);
		offer.HandleReturn();

		await fixture.Launcher.DidNotReceive().OpenAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>());
		fixture.Toast.IsVisible.Should().BeFalse();
		offer.IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a missing application opens its store page and not its website.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenAsync_AppMissing_ShouldOpenTheStorePage()
	{
		fixture.Launcher.OpenAsync(App.StorePage, Arg.Any<CancellationToken>()).Returns(true);

		await viewModel.OpenAsync(App);

		await fixture.Launcher.Received(1).OpenAsync(new Uri("market://details?id=net.easypark.android"), Arg.Any<CancellationToken>());
		await fixture.Launcher.DidNotReceive().OpenAsync(App.Website, Arg.Any<CancellationToken>());
		fixture.Toast.IsVisible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a phone without the application and without a store opens the website.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenAsync_AppAndStoreMissing_ShouldOpenTheWebsite()
	{
		fixture.Launcher.OpenAsync(App.Website, Arg.Any<CancellationToken>()).Returns(true);

		await viewModel.OpenAsync(App);

		await fixture.Launcher.Received(1).OpenAsync(App.Website, Arg.Any<CancellationToken>());
		fixture.Toast.IsVisible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the user is told when nothing can open, and that no timer is offered afterwards.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenAsync_NothingCanOpen_ShouldTellTheUserAndOfferNoTimer()
	{
		await viewModel.OpenAsync(App);
		offer.HandleReturn();

		fixture.Toast.Message.Should().Be("EasyPark could not be opened.");
		offer.IsOpen.Should().BeFalse();
	}
	#endregion

	#region Plate Tests
	/// <summary>
	/// Verifies that the plate of the vehicle is preferred to the one of the card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LoadPlateAsync_VehicleAndCardHaveAPlate_ShouldOfferTheOneOfTheVehicle()
	{
		SaveVehicle(VehiclePlate);
		SaveCard();

		await viewModel.LoadPlateAsync();

		viewModel.Plate.Should().Be(VehiclePlate);
	}

	/// <summary>
	/// Verifies that a vehicle without a plate gives the plate of the card.
	/// </summary>
	/// <param name="vehiclePlate">The empty plate of the vehicle.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task LoadPlateAsync_OnlyTheCardHasAPlate_ShouldOfferTheOneOfTheCard(string? vehiclePlate)
	{
		SaveVehicle(vehiclePlate);
		SaveCard();

		await viewModel.LoadPlateAsync();

		viewModel.Plate.Should().Be(CardPlate);
	}

	/// <summary>
	/// Verifies that nothing is offered or copied when no plate is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CopyPlateAsync_NoPlateSaved_ShouldOfferAndCopyNothing()
	{
		await viewModel.LoadPlateAsync();
		await viewModel.CopyPlateAsync();

		viewModel.HasPlate.Should().BeFalse();
		await clipboard.DidNotReceive().CopyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an unreadable vehicle offers no plate, not even the one of the card, and forgets the plate read before.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LoadPlateAsync_VehicleUnreadable_ShouldOfferNoPlate()
	{
		SaveVehicle(VehiclePlate);
		SaveCard();
		await viewModel.LoadPlateAsync();
		fixture.VehicleStore.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<VehicleDetails?>(new SavedDataUnreadableException("unreadable", "Test.Unreadable", isTemporary: true)));

		await viewModel.LoadPlateAsync();

		viewModel.HasPlate.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the plate goes to the clipboard, and that the app confirms the copy only when the phone does not.
	/// </summary>
	/// <param name="isConfirmedByPhone">Whether the phone confirms the copy by itself.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CopyPlateAsync_PlateSaved_ShouldCopyItAndConfirmOnce(bool isConfirmedByPhone)
	{
		SaveVehicle(VehiclePlate);
		clipboard.CopyAsync(VehiclePlate, Arg.Any<CancellationToken>()).Returns(isConfirmedByPhone);
		await viewModel.LoadPlateAsync();

		await viewModel.CopyPlateAsync();

		await clipboard.Received(1).CopyAsync(VehiclePlate, Arg.Any<CancellationToken>());
		fixture.Toast.IsVisible.Should().Be(!isConfirmedByPhone);
	}
	#endregion
}
