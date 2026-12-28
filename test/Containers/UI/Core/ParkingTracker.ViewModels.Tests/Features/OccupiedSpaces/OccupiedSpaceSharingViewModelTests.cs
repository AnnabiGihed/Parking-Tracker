using NSubstitute;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.ViewModels.Features.OccupiedSpaces;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="OccupiedSpaceSharingViewModel"/>: the sheet opens at every switch on and only its confirmation gives the
///              consent, the switch needs working parking alerts, off withdraws at once, and a failed save shows a message.
/// </summary>
public sealed class OccupiedSpaceSharingViewModelTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The shared car, not shared unless a test says so.
	/// </summary>
	private readonly ICarShareStore shares = Substitute.For<ICarShareStore>();

	/// <summary>
	/// The consent of the account.
	/// </summary>
	private readonly IOccupiedSpaceConsent consent = Substitute.For<IOccupiedSpaceConsent>();

	/// <summary>
	/// The client configuration, which offers the feature unless a test says otherwise.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The parking alerts, which run unless a test says otherwise.
	/// </summary>
	private readonly IParkingAlertCoordinator alerts = Substitute.For<IParkingAlertCoordinator>();

	/// <summary>
	/// The physical activity permission, which is granted unless a test says otherwise.
	/// </summary>
	private readonly IActivityRecognitionPermissions activity = Substitute.For<IActivityRecognitionPermissions>();

	/// <summary>
	/// The view model under test.
	/// </summary>
	private readonly OccupiedSpaceSharingViewModel sharing;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceSharingViewModelTests"/> class.
	/// </summary>
	public OccupiedSpaceSharingViewModelTests()
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { OccupiedSpaces = true });
		alerts.ShouldRunAsync(Arg.Any<CancellationToken>()).Returns(true);
		activity.IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(true);
		consent.IsOn.Returns(false);
		consent.GiveAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		consent.WithdrawAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		sharing = new OccupiedSpaceSharingViewModel(consent, config, alerts, activity, shares);
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the switch says it is paused while the car is shared, and not otherwise.
	/// </summary>
	/// <param name="shared">Whether the car is shared.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void IsPaused_WhenTheCarIsShared_ShouldFollowIt(bool shared)
	{
		shares.IsShared.Returns(shared);

		sharing.IsPaused.Should().Be(shared);
	}

	/// <summary>
	/// Verifies that switching on only opens the sheet, and that the confirmation gives the consent and closes it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SwitchOnThenConfirm_ShouldGiveTheConsentOnlyOnConfirm()
	{
		await sharing.SwitchAsync(true);
		sharing.IsOpen.Should().BeTrue();
		await consent.DidNotReceiveWithAnyArgs().GiveAsync(default);

		await sharing.ConfirmAsync();

		await consent.Received(1).GiveAsync(Arg.Any<CancellationToken>());
		sharing.IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the sheet does not open, and a message says why, when the app could not notice a departure.
	/// </summary>
	/// <param name="alertsRun">Whether the parking alerts can run.</param>
	/// <param name="activityGranted">Whether the physical activity permission is granted.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public async Task SwitchOn_DepartureNotNoticed_ShouldAskForTheAlerts(bool alertsRun, bool activityGranted)
	{
		alerts.ShouldRunAsync(Arg.Any<CancellationToken>()).Returns(alertsRun);
		activity.IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(activityGranted);
		var generation = sharing.SwitchGeneration;

		await sharing.SwitchAsync(true);

		sharing.IsOpen.Should().BeFalse();
		sharing.ErrorText.Should().Be(OccupiedSpaceTexts.NeedsAlerts);
		sharing.SwitchGeneration.Should().BeGreaterThan(generation);
	}

	/// <summary>
	/// Verifies that closing the sheet gives no consent, and that a later confirmation without a sheet is ignored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Close_ShouldGiveNoConsent()
	{
		await sharing.SwitchAsync(true);

		sharing.Close();
		await sharing.ConfirmAsync();

		sharing.IsOpen.Should().BeFalse();
		await consent.DidNotReceiveWithAnyArgs().GiveAsync(default);
	}

	/// <summary>
	/// Verifies that switching off withdraws at once, without a sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SwitchOff_ShouldWithdrawAtOnce()
	{
		await sharing.SwitchAsync(false);

		await consent.Received(1).WithdrawAsync(Arg.Any<CancellationToken>());
		sharing.IsOpen.Should().BeFalse();
		sharing.ErrorText.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed save keeps the sheet open with a message.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_SaveFails_ShouldKeepTheSheetWithAMessage()
	{
		consent.GiveAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));
		await sharing.SwitchAsync(true);

		await sharing.ConfirmAsync();

		sharing.IsOpen.Should().BeTrue();
		sharing.IsBusy.Should().BeFalse();
		sharing.ErrorText.Should().Be(OccupiedSpaceTexts.SaveFailed);
	}

	/// <summary>
	/// Verifies that the switch is drawn while the server offers the feature, and also while it is on, so that it can always be switched off.
	/// </summary>
	/// <param name="offered">Whether the server offers the feature.</param>
	/// <param name="isOn">What the phone knows of the consent.</param>
	/// <param name="expected">Whether the switch is drawn.</param>
	[Theory]
	[InlineData(true, null, true)]
	[InlineData(false, true, true)]
	[InlineData(false, false, false)]
	[InlineData(false, null, false)]
	public void IsVisible_ShouldFollowTheServerAndTheConsent(bool offered, bool? isOn, bool expected)
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { OccupiedSpaces = offered });
		consent.IsOn.Returns(isOn);

		sharing.IsVisible.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a withdrawal made elsewhere, for example with the parking alerts, draws the switch again.
	/// </summary>
	[Fact]
	public void ConsentChangedElsewhere_ShouldDrawTheSwitchAgain()
	{
		var changes = 0;
		sharing.Changed += (_, _) => changes++;

		consent.Changed += Raise.Event();

		changes.Should().Be(1);
	}

	/// <summary>
	/// Verifies that an unknown consent is told and cannot be switched, instead of being drawn as off, until a later read knows it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_Fails_ShouldSayThatItIsUnknown()
	{
		consent.IsOn.Returns((bool?)null);
		consent.RefreshAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));
		sharing.IsUnknown.Should().BeFalse();

		await sharing.LoadAsync();
		sharing.IsUnknown.Should().BeTrue();
		sharing.CanSwitch.Should().BeFalse();

		consent.IsOn.Returns(true);
		consent.RefreshAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		await sharing.LoadAsync();
		sharing.IsUnknown.Should().BeFalse();
		sharing.CanSwitch.Should().BeTrue();
	}
	#endregion

	#region IDisposable Implementation
	/// <summary>
	/// Disposes the view model.
	/// </summary>
	public void Dispose()
	{
		sharing.Dispose();
	}
	#endregion
}
