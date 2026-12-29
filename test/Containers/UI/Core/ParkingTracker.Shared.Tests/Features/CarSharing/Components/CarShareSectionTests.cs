using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Shared.Features.Car.Components;
using ParkingTracker.Shared.Features.CarSharing.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.Shared.Tests.Features.CarSharing.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests what the "Shared car" section shows (ADR-0058).
/// </summary>
public sealed class CarShareSectionTests : UiTestContext
{
	#region Section Tests
	/// <summary>
	/// Verifies that with sharing switched off the section is not there and the server is not asked.
	/// </summary>
	[Fact]
	public void Section_SwitchedOff_ShouldShowNothingAndAskNothing()
	{
		var section = Render<CarShareSection>();

		section.FindAll("#carShareSection").Should().BeEmpty();
		CarShares.ReceivedCalls().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that with sharing offered and nothing shared, both ways to start are shown with what the other person will see.
	/// </summary>
	[Fact]
	public void Section_NothingShared_ShouldOfferBothWays()
	{
		Config.Current.Returns(ClientConfigSnapshot.Default with { CarSharing = true });

		var section = Render<CarShareSection>();

		section.WaitForAssertion(() => section.Find("#carShareStart").TextContent.Should().Contain(CarShareTexts.ShareButton));
		section.Find("#carShareEnter").TextContent.Should().Contain(CarShareTexts.EnterCodeButton);
		section.Markup.Should().Contain(CarShareTexts.ShareWorkOut);
	}

	/// <summary>
	/// Verifies that a member reads what both can do and can stop.
	/// </summary>
	[Fact]
	public void Section_Member_ShouldSayWhoCanDoWhat()
	{
		Config.Current.Returns(ClientConfigSnapshot.Default with { CarSharing = true });
		CarShares.GetAsync(Arg.Any<CancellationToken>()).Returns(new CarShareStatus(CarShareRole.Member, new DateOnly(2026, 12, 1), null));

		var section = Render<CarShareSection>();

		section.WaitForAssertion(() => section.Find("#carShareWho").TextContent.Should().Be(CarShareTexts.MemberText));
		section.Find("#carShareStop").TextContent.Should().Contain(CarShareTexts.StopButton);
	}

	/// <summary>
	/// Verifies that the Car tab says that the car is shared.
	/// </summary>
	[Fact]
	public void CarTab_SharedCar_ShouldSaySo()
	{
		Services.GetRequiredService<ICarShareStore>().Apply(new CarShareStatus(CarShareRole.Owner, new DateOnly(2026, 12, 1), null));
		CarShares.GetAsync(Arg.Any<CancellationToken>()).Returns(new CarShareStatus(CarShareRole.Owner, new DateOnly(2026, 12, 1), null));

		var view = Render<CarView>();

		view.Find("#carShared").TextContent.Should().Be(CarShareTexts.CarChip);
	}
	#endregion
}
