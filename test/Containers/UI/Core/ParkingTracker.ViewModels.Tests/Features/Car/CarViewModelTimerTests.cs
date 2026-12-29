using NSubstitute;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for the parking alerts switch, the parking timer and "I left" with its "Undo" of <see cref="CarViewModel"/>: the switch is saved and
///              starts or stops the service, the timer asks for the notification permission, replaces and schedules the reminders,
///              falls back to inexact alarms with a pointer to the system screen, stops and is forgotten with the car, its texts
///              follow the clock, and the form starts with the maximum stay of the zone when it is known.
/// </summary>
public sealed class CarViewModelTimerTests
{
	#region Alerts Tests
	/// <summary>
	/// Verifies that switching the alerts off withdraws the consent to show the exact space, and that a failure is told.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_Off_ShouldWithdrawTheExactSpaceAndTellAFailure()
	{
		using var ui = new UiFixture();

		await ui.Car.SetAlertsAsync(false);
		await ui.OccupiedSpaceConsent.Received(1).WithdrawAsync(Arg.Any<CancellationToken>());
		ui.Toast.Message.Should().BeEmpty();

		ui.OccupiedSpaceConsent.WithdrawAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));
		await ui.Car.SetAlertsAsync(false);
		ui.Toast.Message.Should().Be(OccupiedSpaceTexts.ToastWithdrawFailed);
	}

	/// <summary>
	/// Verifies that a driver who does not share is not told about a withdrawal that failed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_OffWhileNotSharing_ShouldNotTellAFailedWithdrawal()
	{
		using var ui = new UiFixture();
		ui.OccupiedSpaceConsent.IsOn.Returns(false);
		ui.OccupiedSpaceConsent.WithdrawAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));

		await ui.Car.SetAlertsAsync(false);

		ui.Toast.Message.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that switching the alerts on leaves the consent to show the exact space alone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_On_ShouldNotTouchTheExactSpace()
	{
		using var ui = new UiFixture();
		ui.AlertCoordinator.ApplyAsync(Arg.Any<CancellationToken>()).Returns(true);

		await ui.Car.SetAlertsAsync(true);

		ui.OccupiedSpaceConsent.ReceivedCalls().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that switching the alerts on saves them, asks for the notification permission and applies the service.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_On_ShouldSaveAskPermissionAndApplyTheService()
	{
		using var ui = new UiFixture();
		ui.AlertCoordinator.ApplyAsync(Arg.Any<CancellationToken>()).Returns(true);

		await ui.Car.SetAlertsAsync(true);

		ui.Car.AlertsEnabled.Should().BeTrue();
		await ui.Settings.Received(1).SaveAlertsEnabledAsync(true);
		await ui.Notifier.Received(1).RequestPermissionAsync(Arg.Any<CancellationToken>());
		await ui.AlertCoordinator.Received(1).ApplyAsync(Arg.Any<CancellationToken>());
		ui.Toast.Message.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that switching the alerts on without the location "all the time" tells the user what is missing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_OnWithoutBackgroundLocation_ShouldTellTheUser()
	{
		using var ui = new UiFixture();
		ui.AlertCoordinator.ApplyAsync(Arg.Any<CancellationToken>()).Returns(false);

		await ui.Car.SetAlertsAsync(true);

		ui.Toast.Message.Should().Be("Allow location “all the time” so alerts also work in the background");
	}

	/// <summary>
	/// Verifies that switching the alerts on asks for the physical activity when it is not granted, and says nothing when it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_OnWithActivityNotGranted_ShouldAskForIt()
	{
		using var ui = new UiFixture();
		ui.ActivityPermissions.IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(false);
		ui.ActivityPermissions.RequestAsync(Arg.Any<CancellationToken>()).Returns(true);
		ui.AlertCoordinator.ApplyAsync(Arg.Any<CancellationToken>()).Returns(true);

		await ui.Car.SetAlertsAsync(true);

		await ui.ActivityPermissions.Received(1).RequestAsync(Arg.Any<CancellationToken>());
		ui.Toast.Message.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a refusal of the physical activity is not an error: the alerts still start and the user is told what it costs.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_OnWithActivityRefused_ShouldStillApplyAndTellTheUser()
	{
		using var ui = new UiFixture();
		ui.ActivityPermissions.IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(false);
		ui.ActivityPermissions.RequestAsync(Arg.Any<CancellationToken>()).Returns(false);
		ui.AlertCoordinator.ApplyAsync(Arg.Any<CancellationToken>()).Returns(true);

		await ui.Car.SetAlertsAsync(true);

		await ui.AlertCoordinator.Received(1).ApplyAsync(Arg.Any<CancellationToken>());
		ui.Toast.Message.Should().Be("Allow “Physical activity” in the app settings so alerts use less battery");
	}

	/// <summary>
	/// Verifies that an already granted physical activity is not asked again, and that switching the alerts off never asks.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_ActivityAlreadyGrantedOrOff_ShouldNotAsk()
	{
		using var ui = new UiFixture();

		await ui.Car.SetAlertsAsync(true);
		await ui.Car.SetAlertsAsync(false);

		await ui.ActivityPermissions.DidNotReceive().RequestAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that switching the alerts off saves them, stops the service and does not ask for a permission or complain.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetAlerts_Off_ShouldSaveAndStopTheServiceQuietly()
	{
		using var ui = new UiFixture();

		await ui.Car.SetAlertsAsync(false);

		ui.Car.AlertsEnabled.Should().BeFalse();
		await ui.Settings.Received(1).SaveAlertsEnabledAsync(false);
		await ui.Notifier.DidNotReceive().RequestPermissionAsync(Arg.Any<CancellationToken>());
		await ui.AlertCoordinator.Received(1).ApplyAsync(Arg.Any<CancellationToken>());
		ui.Toast.Message.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the saved switch and timer are read when loaded.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_SavedSwitchAndTimer_ShouldReadThem()
	{
		var saved = new ParkingTimer(UiFixture.Start.AddMinutes(30), 30);
		using var ui = new UiFixture(settings =>
		{
			settings.GetAlertsEnabledAsync().Returns(false);
			settings.GetTimerAsync().Returns(saved);
		});

		await ui.Car.LoadAsync();

		ui.Car.AlertsEnabled.Should().BeFalse();
		ui.Car.Timer.Should().Be(saved);
		ui.Car.ChipVisible.Should().BeTrue();
	}
	#endregion

	#region Timer Tests
	/// <summary>
	/// Verifies that starting the timer replaces the old reminders, schedules the warning and the end, saves the timer and says so.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTimer_TwoHours_ShouldScheduleSaveAndTellTheUser()
	{
		using var ui = new UiFixture();

		var started = await ui.Car.StartTimerAsync();

		started.Should().BeTrue();
		var expected = new ParkingTimer(UiFixture.Start.AddMinutes(120), 120);
		ui.Car.Timer.Should().Be(expected);
		await ui.Alarms.Received(1).CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
		await ui.Alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.Count == 2), Arg.Any<CancellationToken>());
		await ui.Settings.Received(1).SaveTimerAsync(expected);
		ui.Toast.Message.Should().Be("Timer set: 2 h");
	}

	/// <summary>
	/// Verifies that the minutes of the form are limited to 5 when the timer starts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTimer_MinutesBelowMinimum_ShouldStartFiveMinutes()
	{
		using var ui = new UiFixture();
		ui.Car.SetMinutes(1);

		await ui.Car.StartTimerAsync();

		ui.Car.Timer!.Minutes.Should().Be(5);
		ui.Toast.Message.Should().Be("Timer set: 5 min");
	}

	/// <summary>
	/// Verifies that refused notifications stop the timer before anything is scheduled or saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTimer_NotificationsRefused_ShouldNotScheduleAndSay()
	{
		using var ui = new UiFixture();
		ui.Notifier.RequestPermissionAsync(Arg.Any<CancellationToken>()).Returns(false);

		var started = await ui.Car.StartTimerAsync();

		started.Should().BeFalse();
		ui.Car.Timer.Should().BeNull();
		ui.Toast.Message.Should().Be("Allow notifications for the reminder.");
		await ui.Alarms.DidNotReceiveWithAnyArgs().ScheduleAsync(default!, default);
		await ui.Settings.DidNotReceiveWithAnyArgs().SaveTimerAsync(default!);
	}

	/// <summary>
	/// Verifies that when only inexact alarms are possible the timer still runs, the user is told and the system screen opens.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTimer_InexactAlarms_ShouldRunAndOpenTheExactAlarmSettings()
	{
		using var ui = new UiFixture();
		ui.Alarms.ScheduleAsync(Arg.Any<IReadOnlyList<ReminderAlarm>>(), Arg.Any<CancellationToken>()).Returns(AlarmPrecision.Inexact);

		var started = await ui.Car.StartTimerAsync();

		started.Should().BeTrue();
		ui.Car.Timer.Should().NotBeNull();
		ui.Toast.Message.Should().Be("Timer set: 2 h. Allow exact alarms so the reminders come on time.");
		await ui.Alarms.Received(1).OpenExactAlarmSettingsAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that stopping the timer forgets it and cancels the reminders.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StopTimer_RunningTimer_ShouldForgetItAndCancelTheReminders()
	{
		using var ui = new UiFixture();
		await ui.Car.StartTimerAsync();
		ui.Alarms.ClearReceivedCalls();

		await ui.Car.StopTimerAsync();

		ui.Car.Timer.Should().BeNull();
		ui.Car.EndsText.Should().BeNull();
		ui.Car.ReminderText.Should().BeEmpty();
		ui.Car.TimeLeftText.Should().BeEmpty();
		await ui.Settings.Received(1).ClearTimerAsync();
		await ui.Alarms.Received(1).CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that "+30 min" moves the end of a running timer by 30 minutes and keeps the reminders in line.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddTime_RunningTimer_ShouldMoveTheEndByThirtyMinutes()
	{
		using var ui = new UiFixture();
		ui.Car.SetMinutes(60);
		await ui.Car.StartTimerAsync();

		var added = await ui.Car.AddTimeAsync();

		added.Should().BeTrue();
		ui.Car.Timer.Should().Be(new ParkingTimer(UiFixture.Start.AddMinutes(90), 90));
		await ui.Alarms.Received(2).CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that "+30 min" starts a new 30 minute timer when the time is over.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddTime_OverTimer_ShouldStartThirtyMinutesFromNow()
	{
		using var ui = new UiFixture();
		ui.Car.SetMinutes(30);
		await ui.Car.StartTimerAsync();

		ui.Clock.Advance(TimeSpan.FromMinutes(45));
		await ui.Car.AddTimeAsync();

		ui.Car.Timer.Should().Be(new ParkingTimer(UiFixture.Start.AddMinutes(75), 30));
	}

	/// <summary>
	/// Verifies that "+30 min" is not offered without a timer and starts nothing when called anyway.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddTime_NoTimer_ShouldNotBeOfferedAndStartNothing()
	{
		using var ui = new UiFixture();
		ui.Car.CanAddTime.Should().BeFalse();

		var added = await ui.Car.AddTimeAsync();

		added.Should().BeFalse();
		ui.Car.Timer.Should().BeNull();
		await ui.Settings.DidNotReceiveWithAnyArgs().SaveTimerAsync(default!);

		await ui.Car.StartTimerAsync();
		ui.Car.CanAddTime.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that forgetting the car also stops the timer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_RunningTimer_ShouldStopTheTimerToo()
	{
		using var ui = new UiFixture();
		await ui.Car.StartTimerAsync();

		await ui.Car.ForgetAsync();

		ui.Car.Timer.Should().BeNull();
		await ui.Settings.Received(1).ClearTimerAsync();
	}
	#endregion

	#region Forget And Undo Tests
	/// <summary>
	/// Verifies that clearing the car while a timer runs says so in a message with "Undo" that stays for 8 seconds.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_CarAndTimer_ShouldOfferUndoForEightSeconds()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		await ui.Car.StartTimerAsync();

		await ui.Car.ForgetAsync();

		ui.Toast.Message.Should().Be("Car cleared and timer stopped.");
		ui.Toast.PendingAction.Should().NotBeNull().And.Match<ToastAction>(action => action.Label == "Undo");
		ui.Clock.Advance(TimeSpan.FromMilliseconds(7999));
		ui.Toast.IsVisible.Should().BeTrue();
		ui.Clock.Advance(TimeSpan.FromMilliseconds(1));
		ui.Toast.IsVisible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that clearing the car without a timer says only that the car is cleared.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_CarWithoutTimer_ShouldSayCarCleared()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();

		await ui.Car.ForgetAsync();

		ui.Toast.Message.Should().Be("Car cleared.");
		ui.Toast.PendingAction.Should().NotBeNull();
	}

	/// <summary>
	/// Verifies that "Undo" saves the car back and schedules the alarms of the timer again, without a message.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Undo_TimerStillRunning_ShouldRestoreCarAndTimerQuietly()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		ui.Car.SetMinutes(60);
		await ui.Car.StartTimerAsync();
		var timer = ui.Car.Timer;
		await ui.Car.ForgetAsync();
		ui.Alarms.ClearReceivedCalls();
		ui.Settings.ClearReceivedCalls();
		ui.Settings.GetCarAsync().Returns((ParkedCar?)null);

		await ui.Toast.RunActionAsync();

		ui.Car.Car.Should().NotBeNull();
		ui.Car.Timer.Should().Be(timer);
		await ui.Settings.Received(1).SaveCarAsync(Arg.Is<ParkedCar>(car => car.Point == UiFixture.Here));
		await ui.Settings.Received(1).SaveTimerAsync(timer!);
		await ui.Alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.Count == 2), Arg.Any<CancellationToken>());
		ui.Toast.IsVisible.Should().BeFalse();
		ui.Toast.Message.Should().Be("Car cleared and timer stopped.");
		await ui.Notifier.Received(1).RequestPermissionAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that "Undo" after the time of the timer ended restores only the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Undo_TimerEnded_ShouldRestoreOnlyTheCar()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		ui.Car.SetMinutes(30);
		await ui.Car.StartTimerAsync();
		ui.Clock.Advance(TimeSpan.FromMinutes(31));
		await ui.Car.ForgetAsync();
		ui.Alarms.ClearReceivedCalls();
		ui.Settings.GetCarAsync().Returns((ParkedCar?)null);

		await ui.Toast.RunActionAsync();

		ui.Car.Car.Should().NotBeNull();
		ui.Car.Timer.Should().BeNull();
		await ui.Alarms.DidNotReceiveWithAnyArgs().ScheduleAsync(default!, default);
	}

	/// <summary>
	/// Verifies that "Undo" keeps a car that the background watcher saved during the undo window, and leaves the timer and the alarms alone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Undo_CarSavedMeanwhile_ShouldKeepTheNewerCarAndLeaveTheTimerAlone()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		await ui.Car.StartTimerAsync();
		await ui.Car.ForgetAsync();
		ui.Alarms.ClearReceivedCalls();
		ui.Settings.ClearReceivedCalls();
		ui.Settings.GetCarAsync().Returns(new ParkedCar(new GeoPoint(50.9, 4.4), UiFixture.Start, string.Empty, "Newer street"));

		await ui.Toast.RunActionAsync();

		await ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
		await ui.Settings.DidNotReceiveWithAnyArgs().SaveTimerAsync(default!);
		await ui.Alarms.DidNotReceiveWithAnyArgs().ScheduleAsync(default!, default);
		await ui.Alarms.DidNotReceiveWithAnyArgs().CancelAsync(default, default);
		ui.Car.Timer.Should().BeNull();
	}

	/// <summary>
	/// Verifies that "Undo" does not replace a car that the view model already holds.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Undo_CarAlreadyShown_ShouldNotSaveTheOldCar()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		await ui.Car.ForgetAsync();
		ui.Settings.GetCarAsync().Returns((ParkedCar?)null);
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.HandleMapClickAsync(new GeoPoint(50.9, 4.4));
		await ui.Car.SaveHereAsync();
		ui.Settings.ClearReceivedCalls();

		await ui.Toast.RunActionAsync();

		await ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
	}

	/// <summary>
	/// Verifies that a refused save during "Undo" is told to the user and leaves no car on screen that is not saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Undo_StoreRefuses_ShouldTellTheUserAndKeepTheScreenConsistent()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		await ui.Car.ForgetAsync();
		ui.Settings.GetCarAsync().Returns((ParkedCar?)null);
		ui.Settings.SaveCarAsync(default!).ReturnsForAnyArgs(Task.FromException<CarSaveOutcome>(new InvalidOperationException("refused")));

		await ui.Toast.RunActionAsync();

		ui.Car.Car.Should().BeNull();
		ui.Toast.Message.Should().Be("The car could not be restored.");
	}

	/// <summary>
	/// Verifies that a scheduler that fails during "Undo" is told to the user and leaves no timer that is not scheduled.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Undo_SchedulerFails_ShouldTellTheUserAndNotKeepTheTimer()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		await ui.Car.StartTimerAsync();
		await ui.Car.ForgetAsync();
		ui.Settings.GetCarAsync().Returns((ParkedCar?)null);
		ui.Alarms.ScheduleAsync(default!, default).ReturnsForAnyArgs(Task.FromException<AlarmPrecision>(new InvalidOperationException("no alarm service")));

		await ui.Toast.RunActionAsync();

		ui.Car.Timer.Should().BeNull();
		ui.Toast.Message.Should().Be("The car could not be restored.");
	}

	/// <summary>
	/// Verifies that "I left" leaves the car with its timer in one step and cancels the reminders.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_RunningTimer_ShouldLeaveTheCarAndCancelTheAlarms()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		await ui.Car.StartTimerAsync();
		ui.Alarms.ClearReceivedCalls();
		ui.Settings.ClearReceivedCalls();

		await ui.Car.ForgetAsync();

		await ui.Settings.Received(1).LeaveCarAsync(Arg.Any<ParkedCar>());
		await ui.Alarms.Received(1).CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
		ui.Car.Timer.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the reminders of the timer carry when the stored car was parked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTimer_SavedCar_ShouldPutTheCarsTimeInTheAlarms()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		var parked = ui.Car.Car!.Time;
		ui.Settings.GetSavedCarTimeAsync().Returns(parked);

		await ui.Car.StartTimerAsync();

		await ui.Alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.All(alarm => alarm.CarParkedAt == parked)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the reminders of a car the server does not hold carry no time, although the screen shows the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTimer_CarNotOnTheServer_ShouldPutNoTimeInTheAlarms()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();

		await ui.Car.StartTimerAsync();

		await ui.Alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.All(alarm => alarm.CarParkedAt == null)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a store that never answers keeps the old alarms until the limit, then plans them without the car's time.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTimer_CarTimeNeverAnswered_ShouldCancelOnlyAfterTheLimitAndPlanWithoutATime()
	{
		using var ui = SavedCarFixture();
		await ui.Car.LoadAsync();
		ui.Settings.GetSavedCarTimeAsync().Returns(new TaskCompletionSource<DateTimeOffset?>().Task);
		ui.Alarms.ClearReceivedCalls();

		var started = ui.Car.StartTimerAsync();
		await ui.Alarms.DidNotReceiveWithAnyArgs().CancelAsync(default);
		ui.Clock.Advance(TimeSpan.FromSeconds(5));
		await started;

		await ui.Alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.All(alarm => alarm.CarParkedAt == null)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that clearing when no car is saved offers no "Undo".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_NoCar_ShouldOfferNothing()
	{
		using var ui = new UiFixture();

		await ui.Car.ForgetAsync();

		ui.Toast.PendingAction.Should().BeNull();
	}
	#endregion

	#region Stepper Tests
	/// <summary>
	/// Verifies that the stepper moves the length by 15 minutes and stops at 15 minutes and 24 hours.
	/// </summary>
	[Fact]
	public void Stepper_ShortAndLong_ShouldStepByFifteenWithinTheBounds()
	{
		using var ui = new UiFixture();
		ui.Car.SetMinutes(30);

		ui.Car.Shorten();
		ui.Car.Minutes.Should().Be(15);
		ui.Car.CanShorten.Should().BeFalse();
		ui.Car.Shorten();
		ui.Car.Minutes.Should().Be(15);
		ui.Car.Lengthen();
		ui.Car.Minutes.Should().Be(30);

		ui.Car.SetMinutes(1430);
		ui.Car.Lengthen();
		ui.Car.Minutes.Should().Be(1440);
		ui.Car.CanLengthen.Should().BeFalse();
		ui.Car.Lengthen();
		ui.Car.Minutes.Should().Be(1440);
	}

	/// <summary>
	/// Verifies the line of the sheet with the end and the reminder of the length it holds, and the texts that follow a running timer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Sheet_Texts_ShouldFollowTheLengthAndTheRunningTimer()
	{
		using var ui = new UiFixture();
		ui.Car.SetMinutes(60);

		ui.Car.SheetEndsText.Should().Be("Ends at 11:00 \u00B7 reminder at 10:50");
		ui.Car.SheetTitle.Should().Be("Parking timer");
		ui.Car.StartLabel.Should().Be("Start timer");

		await ui.Car.StartTimerAsync();

		ui.Car.SheetTitle.Should().Be("Change the timer");
		ui.Car.StartLabel.Should().Be("Update timer");
	}
	#endregion

	#region Text Tests
	/// <summary>
	/// Verifies that the texts of the ring and the badge follow the clock, warn under 15 minutes and say the time is over.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Texts_ClockAdvances_ShouldFollowTheTimeLeftAndTheTone()
	{
		using var ui = new UiFixture();
		ui.Car.SetMinutes(60);
		await ui.Car.StartTimerAsync();

		ui.Car.EndsText.Should().Be("Ends at 11:00");
		ui.Car.ReminderText.Should().Be("Reminder at 10:50, and at the end.");
		ui.Car.TimeLeftText.Should().Be("1:00");
		ui.Car.BadgeText.Should().Be("1:00");
		ui.Car.BadgeHint.Should().Be("left");
		ui.Car.TabName.Should().Be("Car, 1 hour left");
		ui.Car.Tone.Should().Be(TimerTone.Calm);
		ui.Car.RingPercent.Should().Be(100);

		ui.Clock.Advance(TimeSpan.FromMinutes(46));
		ui.Car.TimeLeftText.Should().Be("0:14");
		ui.Car.TabName.Should().Be("Car, 14 minutes left");
		ui.Car.Tone.Should().Be(TimerTone.Warn);
		ui.Car.ReminderText.Should().Be("Less than 15 minutes left.");
		ui.Car.RingPercent.Should().Be(23);

		ui.Clock.Advance(TimeSpan.FromMinutes(15));
		ui.Car.EndsText.Should().Be("Your parking time is over.");
		ui.Car.ReminderText.Should().Be("The time is over.");
		ui.Car.BadgeText.Should().Be("0:00");
		ui.Car.BadgeHint.Should().Be("over");
		ui.Car.TabName.Should().Be("Car, time is over");
		ui.Car.Tone.Should().Be(TimerTone.Over);
		ui.Car.RingPercent.Should().Be(0);
	}

	/// <summary>
	/// Verifies that the badge is hidden without a car and a timer, and is a dot with "car saved" for a car without a timer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Badge_CarWithoutTimer_ShouldBeADot()
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, string.Empty, string.Empty)));
		ui.Car.ChipVisible.Should().BeFalse();
		ui.Car.TabName.Should().Be("Car");

		await ui.Car.LoadAsync();

		ui.Car.ChipVisible.Should().BeTrue();
		ui.Car.BadgeText.Should().BeEmpty();
		ui.Car.BadgeHint.Should().Be("car saved");
		ui.Car.TabName.Should().Be("Car, saved");
		ui.Car.Tone.Should().Be(TimerTone.Calm);
		ui.Car.RingPercent.Should().Be(0);
	}

	/// <summary>
	/// Verifies that the view model raises its change event every 30 seconds, so that the time left is written again.
	/// </summary>
	[Fact]
	public void Refresh_ThirtySecondsPass_ShouldRaiseChanged()
	{
		using var ui = new UiFixture();
		var changes = 0;
		ui.Car.Changed += (_, _) => changes++;

		ui.Clock.Advance(TimeSpan.FromSeconds(30));

		changes.Should().Be(1);
	}
	#endregion

	#region Default Length Tests
	/// <summary>
	/// Verifies that opening the timer sheet sets the form to the maximum stay of the zone of the last answer, as the first version did.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_ZoneWithMaximumStay_ShouldStartTheFormWithIt()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(InZoneWithMaximumStay(90));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		ui.Car.OpenTimerSheet();

		ui.Car.Minutes.Should().Be(90);
	}

	/// <summary>
	/// Verifies that the form keeps its length when the zone has no maximum stay.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_ZoneWithoutMaximumStay_ShouldKeepTheDefaultLength()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(InZoneWithMaximumStay(null));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		ui.Car.OpenTimerSheet();

		ui.Car.Minutes.Should().Be(CarViewModel.DefaultMinutes);
	}

	/// <summary>
	/// Verifies that a running timer keeps the form as it is, so that the maximum stay does not overwrite what the user chose.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_TimerRuns_ShouldNotOverwriteTheForm()
	{
		using var ui = new UiFixture(settings => settings.GetTimerAsync().Returns(new ParkingTimer(UiFixture.Start.AddMinutes(30), 30)));
		ui.AnswerChecks(InZoneWithMaximumStay(90));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);
		await ui.Car.LoadAsync();
		ui.Car.SetMinutes(45);

		ui.Car.OpenTimerSheet();

		ui.Car.Minutes.Should().Be(45);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the fixture whose settings already hold a parked car at <see cref="UiFixture.Here"/>.
	/// </summary>
	/// <returns>The fixture.</returns>
	private static UiFixture SavedCarFixture()
	{
		return new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, string.Empty, "Rue de la Loi 1")));
	}

	/// <summary>
	/// Builds a decision in a zone whose rule has the given maximum stay.
	/// </summary>
	/// <param name="maximumStay">The maximum stay in minutes, or <see langword="null"/>.</param>
	/// <returns>The decision.</returns>
	private static SpotDecision InZoneWithMaximumStay(int? maximumStay)
	{
		var surface = new ZoneSurface("1", "Avenue Louise", "Louizalaan", "IXELLES", 1, null, new SurfaceShape([]));
		var rule = new ParkingRule(ZoneType.Payable, "rule", new HashSet<DayOfWeek>(), null, null, false, null, null, maximumStay, null);
		return SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable), new ZoneReading(surface, rule, null));
	}
	#endregion
}
