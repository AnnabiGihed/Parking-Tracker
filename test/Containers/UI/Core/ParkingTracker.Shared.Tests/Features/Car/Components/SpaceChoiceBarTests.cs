using Bunit;
using NSubstitute;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Shared.Features.Car.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shared.Navigation;

namespace ParkingTracker.Shared.Tests.Features.Car.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for <see cref="SpaceChoiceBar"/>: the question, the hint and the two buttons, "Confirm" saves the car at
///              the space, and "Not in a marked space" and the back button close the choice without saving.
/// </summary>
public sealed class SpaceChoiceBarTests : UiTestContext
{
	#region Bar Tests
	/// <summary>
	/// Verifies the texts of the bar.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Open_ShouldAskTheQuestion()
	{
		await OpenAsync();

		var cut = Render<SpaceChoiceBar>();

		cut.Find("#spaceChoiceTitle").TextContent.Should().Be("Which space is your car in?");
		cut.Find(".place-confirm-hint").TextContent.Should().Be("Tap the right point on the map");
		cut.Find("#spaceNone").TextContent.Should().Contain("Not in a marked space");
		cut.Find("#spaceConfirm").TextContent.Should().Contain("Confirm");
	}

	/// <summary>
	/// Verifies that "Confirm" saves the car at the selected space.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_Tap_ShouldMoveTheCar()
	{
		var choice = await OpenAsync();
		var cut = Render<SpaceChoiceBar>();

		await cut.Find("#spaceConfirm").ClickAsync();

		_ = Settings.Received(1).SaveCarAsync(Arg.Is<ParkedCar>(car => car.Point == Here));
		choice.IsActive.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that "Not in a marked space" closes the choice and saves nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NotMarked_Tap_ShouldCloseWithoutSaving()
	{
		var choice = await OpenAsync();
		var cut = Render<SpaceChoiceBar>();

		await cut.Find("#spaceNone").ClickAsync();

		choice.IsActive.Should().BeFalse();
		_ = Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
	}

	/// <summary>
	/// Verifies that the back button of the phone closes the choice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Back_ShouldCloseTheChoice()
	{
		var choice = await OpenAsync();
		var cut = Render<SpaceChoiceBar>();

		var handled = Resolve<IBackNavigation>().TryGoBack();

		handled.Should().BeTrue();
		await cut.WaitForAssertionAsync(() => choice.IsActive.Should().BeFalse());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Opens the choice for a saved car with one space at it.
	/// </summary>
	/// <returns>A task with the open view model.</returns>
	private async Task<SpaceChoiceViewModel> OpenAsync()
	{
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, "Free here", string.Empty));
		AnswerSpaces(Here);
		var choice = Resolve<SpaceChoiceViewModel>();
		await choice.StartAsync().ConfigureAwait(false);
		return choice;
	}
	#endregion
}
