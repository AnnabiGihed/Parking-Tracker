using NSubstitute;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="DroveAwayOnScreenResponder"/>: a departure found while the app is on screen shows the
///              message and reads the saved car again, which the handler cleared, so that the car chip is hidden.
/// </summary>
public sealed class DroveAwayOnScreenResponderTests
{
	#region Respond Tests
	/// <summary>
	/// Verifies that the message is shown and the cleared car is read again, which hides the car chip.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Respond_CarWasCleared_ShouldShowTheMessageAndHideTheChip()
	{
		var saved = new ParkedCar(UiFixture.Here, UiFixture.Start, "Paid parking", string.Empty);
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(saved));
		await ui.Car.LoadAsync();
		ui.Car.ChipVisible.Should().BeTrue();
		ui.Settings.GetCarAsync().Returns((ParkedCar?)null);
		var responder = new DroveAwayOnScreenResponder(ui.Toast, ui.Car);

		await responder.RespondAsync();

		ui.Toast.Message.Should().Be(CarTexts.DroveAwayToast);
		ui.Car.Car.Should().BeNull();
		ui.Car.ChipVisible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a missing view model is rejected.
	/// </summary>
	[Fact]
	public void Constructor_NullArgument_ShouldThrow()
	{
		using var ui = new UiFixture();

		var act = () => new DroveAwayOnScreenResponder(ui.Toast, null!);

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
