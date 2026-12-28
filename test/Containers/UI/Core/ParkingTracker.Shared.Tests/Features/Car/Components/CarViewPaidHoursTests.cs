using Bunit;
using NSubstitute;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.Shared.Features.Car.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;

namespace ParkingTracker.Shared.Tests.Features.Car.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the line of the Car tab about the paid hours (ADR-0056).
/// </summary>
public sealed class CarViewPaidHoursTests : UiTestContext
{
	#region Line Tests
	/// <summary>
	/// Verifies that the line is under the headline when an alert is planned, and absent otherwise.
	/// </summary>
	/// <param name="planned">Whether a plan exists.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Render_ParkedCar_ShouldShowTheLineOnlyWithAPlan(bool planned)
	{
		var start = new DateTimeOffset(2026, 11, 18, 9, 0, 0, TimeSpan.FromHours(1));
		Planner.CurrentPlan.Returns(planned ? new MoveCarPlan([start], MoveCarKind.Pay) : null);
		Notifier.ArePaidHoursAlertsAllowedAsync(Arg.Any<CancellationToken>()).Returns(true);
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, "Paid parking", "Rue Test"));
		var cut = Render<CarView>();

		await cut.InvokeAsync(() => Resolve<CarViewModel>().LoadAsync());

		await cut.WaitForAssertionAsync(() => cut.FindAll("#carTitle").Should().ContainSingle());
		if (planned)
		{
			cut.Find("#carPaidHours").TextContent.Should().Be("Paid hours start tomorrow at 09:00. We'll warn you at 08:30.");
		}
		else
		{
			cut.FindAll("#carPaidHours").Should().BeEmpty();
		}
	}
	#endregion
}
