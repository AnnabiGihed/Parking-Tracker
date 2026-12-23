using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using ParkingTracker.ViewModels.Features.SpotCheck.Tracking;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.SpotCheck;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="SpotCheckViewModel"/>: stale fixes are ignored, a fix triggers a check by the tracking
///              rules, a pause in the fixes keeps the answer, a failed location and a lost connection say "can't verify" and cannot be overwritten by a
///              check that finishes late, a tap on the map drops a pin, a failing background check is told to the user, and the
///              nearest-spot search follows an answer that is not free, and the place of a stop found while the app was on screen is
///              checked unless the user is already followed.
/// </summary>
public sealed class SpotCheckViewModelTests
{
	#region Test Infrastructure
	/// <summary>
	/// Gives a place that is further from the test place by about 33 metres for each step, far enough for a new check.
	/// </summary>
	/// <param name="steps">How many steps.</param>
	/// <returns>The place.</returns>
	private static GeoPoint Further(int steps) => new(UiFixture.Here.Latitude + (0.0003 * steps), UiFixture.Here.Longitude);
	#endregion

	#region Fix Tests
	/// <summary>
	/// Verifies that a fix older than 15 seconds is ignored: no position, no check.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FixReceived_StaleFix_ShouldBeIgnored()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();

		ui.RaiseFix(new GpsFix(UiFixture.Here, 10, null, UiFixture.Start.AddSeconds(-16)));

		ui.Spot.Me.Should().BeNull();
		await ui.Sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a fresh fix while following is checked with its accuracy and the answer is shown with its chips.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FixReceived_WhileFollowing_ShouldCheckAndShowTheAnswer()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();

		ui.RaiseFix(ui.FixNow(accuracy: 12));

		await ui.Sender.Received(1).Send(Arg.Is<DecideSpotQuery>(q => Math.Abs((q.AccuracyMeters ?? 0) - 12) < 0.001 && Math.Abs(q.Latitude - UiFixture.Here.Latitude) < 0.000001), Arg.Any<CancellationToken>());
		ui.Spot.Status.Title.Should().Be("Pay here");
		ui.Spot.Status.Detail.Should().Be("The street list of your sector is not available.");
		ui.Spot.Chips.Select(chip => chip.Text).Should().Contain("My position ±12 m");
		ui.Spot.IsChecking.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a fix is not checked when the user is not followed, but the position is kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FixReceived_NotFollowing_ShouldKeepThePositionWithoutChecking()
	{
		using var ui = new UiFixture();

		ui.RaiseFix(ui.FixNow());

		ui.Spot.Me.Should().NotBeNull();
		await ui.Sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that while following is suspended neither a fix nor a new start of following moves the map, that following stays on,
	/// and that after it is resumed the next fix moves the map again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FixReceived_FollowingSuspended_ShouldKeepThePositionButNotMoveTheMap()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();
		var requests = 0;
		ui.Spot.ViewRequested += (_, _) => requests++;
		ui.Spot.SuspendFollowing();

		ui.RaiseFix(ui.FixNow());

		requests.Should().Be(0);
		ui.Spot.Me.Should().NotBeNull();
		ui.Spot.IsTracking.Should().BeTrue();
		ui.Spot.IsFollowSuspended.Should().BeTrue();

		await ui.Spot.StartTrackingAsync();
		requests.Should().Be(0);

		ui.Spot.ResumeFollowing();
		ui.RaiseFix(ui.FixNow());

		requests.Should().Be(1);
		ui.Spot.IsFollowSuspended.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a small move shortly after a check does not start another one, and a move of more than 8 metres does.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FixReceived_SmallThenBigMove_ShouldCheckOnlyAfterTheBigMove()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());

		ui.RaiseFix(ui.FixNow(new GeoPoint(UiFixture.Here.Latitude + 0.00003, UiFixture.Here.Longitude)));
		await ui.Sender.Received(1).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		ui.RaiseFix(ui.FixNow(new GeoPoint(UiFixture.Here.Latitude + 0.0002, UiFixture.Here.Longitude)));

		await ui.Sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a better accuracy after an answer for a poor fix is checked at once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FixReceived_AccuracyImproves_ShouldCheckAgain()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SourceUnreachable)));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow(accuracy: 60));

		ui.RaiseFix(ui.FixNow(accuracy: 15));

		await ui.Sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Tick Tests
	/// <summary>
	/// Verifies that 30 seconds without a check make the periodic look check the spot again while the fix is fresh.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Tick_ThirtySecondsWithoutCheck_ShouldCheckAgain()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		ui.Clock.Advance(TimeSpan.FromSeconds(25));
		ui.RaiseFix(ui.FixNow());
		await ui.Sender.Received(1).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());

		ui.Clock.Advance(TimeSpan.FromSeconds(6));
		await ui.Spot.TickAsync();

		await ui.Sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the first fix after a pause in the fixes checks the place again, so that the answer kept during the pause
	/// does not outlive a move.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Fix_FirstFixAfterAPause_ShouldCheckAgain()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		ui.Clock.Advance(TimeSpan.FromSeconds(31));
		await ui.Spot.TickAsync();
		await ui.Sender.Received(1).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());

		ui.RaiseFix(ui.FixNow());

		await ui.Sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that when the last fix is older than 15 seconds the answer stays and nothing is checked (owner rule R2: no
	/// "lost signal" message when the fixes pause).
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Tick_LastFixOlderThanFifteenSeconds_ShouldKeepTheAnswerAndNotCheck()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		var answer = ui.Spot.Status;
		ui.Clock.Advance(TimeSpan.FromSeconds(31));

		await ui.Spot.TickAsync();

		ui.Spot.Status.Should().Be(answer);
		ui.Spot.Status.Title.Should().NotBe("Can't check right now");
		await ui.Sender.Received(1).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the periodic timer of the view model calls the tick every five seconds.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTracking_Timer_ShouldLookEveryFiveSeconds()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		ui.Clock.Advance(TimeSpan.FromSeconds(16));
		ui.RaiseFix(ui.FixNow());

		ui.Clock.Advance(FixWatchdog.Interval);
		ui.Clock.Advance(TimeSpan.FromSeconds(10));
		ui.Clock.Advance(TimeSpan.FromSeconds(5));

		await ui.Sender.Received().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		ui.Spot.IsTracking.Should().BeTrue();
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a failed location without a pin says "can't verify", stops the following and asks for the permission banner to refresh.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_NoPin_ShouldSayCantVerifyAndStopFollowing()
	{
		using var ui = new UiFixture();
		var failed = false;
		ui.Spot.LocationFailed += (_, _) => failed = true;
		await ui.Spot.StartTrackingAsync();

		ui.RaiseLocationError("location not allowed");

		ui.Spot.Status.Detail.Should().Be("No GPS position. Allow location for this app, or tap the map.");
		ui.Spot.IsTracking.Should().BeFalse();
		failed.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an interrupted location keeps the following, keeps the "Finding your position…" busy state and lets the
	/// next fix answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_Interrupted_ShouldKeepFollowingAndAnswerOnTheNextFix()
	{
		using var ui = new UiFixture();
		var failed = false;
		ui.Spot.LocationFailed += (_, _) => failed = true;
		await ui.Spot.StartTrackingAsync();

		ui.RaiseLocationError("no position available", LocationErrorKind.Interrupted);

		ui.Spot.IsTracking.Should().BeTrue();
		failed.Should().BeFalse();
		ui.Spot.Status.Detail.Should().Be(SpotCheckTexts.FindingPosition);
		ui.Spot.Status.IsBusy.Should().BeTrue();

		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		ui.RaiseFix(ui.FixNow());

		ui.Spot.Status.Title.Should().Be("Pay here");
	}

	/// <summary>
	/// Verifies that an interruption after a fix keeps the answer of that fix instead of replacing it with "can't verify".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_InterruptedAfterAFix_ShouldKeepTheAnswer()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		ui.RaiseFix(ui.FixNow());

		ui.RaiseLocationError("no position available", LocationErrorKind.Interrupted);

		ui.Spot.Status.Title.Should().Be("Pay here");
		ui.Spot.IsTracking.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a real stop still says "can't verify" after a fix.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_StoppedAfterAFix_ShouldSayCantVerify()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		ui.RaiseFix(ui.FixNow());

		ui.RaiseLocationError("location not allowed");

		ui.Spot.Status.Detail.Should().Be("No GPS position. Allow location for this app, or tap the map.");
		ui.Spot.IsTracking.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a second start of the following checks the last known position at once, so that an interruption before the
	/// next fix keeps that answer instead of a "no position" message.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_InterruptedAfterARestart_ShouldKeepTheAnswerOfTheKnownPosition()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		ui.RaiseFix(ui.FixNow());
		await ui.Spot.StopTrackingAsync();
		await ui.Spot.StartTrackingAsync();

		ui.RaiseLocationError("no position available", LocationErrorKind.Interrupted);

		ui.Spot.Status.Title.Should().Be("Pay here");
		ui.Spot.Status.Detail.Should().NotContain("No GPS position");
	}

	/// <summary>
	/// Verifies that an answer that an interruption kept stays when no fix comes for a long time: the watchdog does not replace it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Tick_AfterAnInterruptionWithoutAFurtherFix_ShouldKeepTheAnswer()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		ui.RaiseFix(ui.FixNow());
		ui.RaiseLocationError("no position available", LocationErrorKind.Interrupted);
		ui.Spot.Status.Title.Should().Be("Pay here");
		ui.Clock.Advance(TimeSpan.FromSeconds(31));

		await ui.Spot.TickAsync();

		ui.Spot.Status.Title.Should().Be("Pay here");
		ui.Spot.Status.Detail.Should().NotContain("signal");
	}

	/// <summary>
	/// Verifies that an interrupted location shows nothing new while a pin is shown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_InterruptedWithPin_ShouldShowNothing()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		ui.RaiseLocationError("no position available", LocationErrorKind.Interrupted);

		ui.Spot.Status.Title.Should().Be("Pay here");
		ui.Toast.Message.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed location keeps the answer for the pin and tells the user in the toast.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_WithPin_ShouldKeepTheAnswerAndToast()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		ui.RaiseLocationError("no signal");

		ui.Spot.Status.Title.Should().Be("Pay here");
		ui.Toast.Message.Should().Be("No GPS: showing the pin you dropped");
	}

	/// <summary>
	/// Verifies that a check that cannot run shows "can't verify" with the reason.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_QueryFails_ShouldShowUnexpectedError()
	{
		using var ui = new UiFixture();
		ui.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("Validation.Failed", "latitude out of range")));

		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		ui.Spot.Status.Title.Should().Be("Can't check right now");
		ui.Spot.Status.Detail.Should().Be("Unexpected error.");
	}

	/// <summary>
	/// Verifies that losing the connection says "can't verify" and that coming back checks again with a toast.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleConnectivityChange_OfflineThenOnline_ShouldSayCantVerifyThenCheckAgain()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		await ui.Spot.HandleConnectivityChangeAsync(false);
		ui.Spot.Status.Detail.Should().Be("No connection. The app never guesses free.");
		await ui.Spot.HandleConnectivityChangeAsync(true);

		ui.Toast.Message.Should().Be("Back online");
		await ui.Sender.Received(2).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Card Announcement Tests
	/// <summary>
	/// Verifies that a card announced before the first fix does not get in the way: the fix that follows still shows the position
	/// and the answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RecheckAsync_CardAnnouncedBeforeFirstFix_ShouldStillShowPositionAndAnswerForTheFix()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();

		await ui.Spot.RecheckAsync();
		ui.RaiseFix(ui.FixNow(accuracy: 5));

		ui.Spot.Me.Should().NotBeNull();
		ui.Spot.Chips.Select(chip => chip.Text).Should().Contain("My position ±5 m");
		ui.Spot.Status.Title.Should().NotBeEmpty();
		ui.Spot.IsChecking.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a card announced while the check of a fix is still running replaces it by a newer check, and that the newer
	/// answer is the one that is shown, with the position.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RecheckAsync_CardAnnouncedWhileFixIsChecked_ShouldShowTheNewerAnswer()
	{
		using var ui = new UiFixture();
		var pending = HoldChecks(ui);
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow(accuracy: 5));
		ui.AnswerChecks(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.Offline)));

		await ui.Spot.RecheckAsync();
		pending.SetResult(Result.Success(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.OffStreet))));

		ui.Spot.Status.Detail.Should().Be("No internet connection. The app only answers with live data.");
		ui.Spot.Status.Title.Should().NotBe("Pay here");
		ui.Spot.Chips.Select(chip => chip.Text).Should().Contain("My position ±5 m");
		ui.Spot.IsChecking.Should().BeFalse();
	}
	#endregion

	#region Stale Answer Tests
	/// <summary>
	/// Verifies that a check that finishes after the tracker stopped does not bring back an old "free" answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_CheckFinishesAfterStop_ShouldNotOverwriteCantVerify()
	{
		using var ui = new UiFixture();
		var pending = HoldChecks(ui);
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());

		ui.RaiseLocationError("location not allowed");
		pending.SetResult(Result.Success(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable))));

		ui.Spot.Status.Detail.Should().Contain("No GPS position.");
		ui.Spot.IsChecking.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a check that finishes after the loss of the connection does not bring back an old "free" answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleConnectivityChange_CheckFinishesAfterOffline_ShouldNotOverwriteCantVerify()
	{
		using var ui = new UiFixture();
		var pending = HoldChecks(ui);
		var check = ui.Spot.HandleMapClickAsync(UiFixture.Here);

		await ui.Spot.HandleConnectivityChangeAsync(false);
		pending.SetResult(Result.Success(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable))));
		await check;

		ui.Spot.Status.Detail.Should().Be("No connection. The app never guesses free.");
		ui.Spot.IsChecking.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a check that finishes after a failed location does not bring back an old "free" answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LocationError_CheckFinishesAfterError_ShouldNotOverwriteCantVerify()
	{
		using var ui = new UiFixture();
		var pending = HoldChecks(ui);
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());

		ui.RaiseLocationError("no signal");
		pending.SetResult(Result.Success(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.SectorListUnavailable))));

		ui.Spot.Status.Detail.Should().Be("No GPS position. Allow location for this app, or tap the map.");
		ui.Spot.IsChecking.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the answer of an older check does not replace the answer of a newer one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandlePinMoved_OlderCheckAnswersLast_ShouldBeDropped()
	{
		using var ui = new UiFixture();
		var older = new TaskCompletionSource<Result<SpotDecision>>();
		var newer = new TaskCompletionSource<Result<SpotDecision>>();
		ui.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(older.Task, newer.Task);

		var first = ui.Spot.HandlePinMovedAsync(UiFixture.Here);
		var second = ui.Spot.HandlePinMovedAsync(UiFixture.Here);
		newer.SetResult(Result.Success(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.OffStreet))));
		older.SetResult(Result.Success(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.Offline))));
		await Task.WhenAll(first, second);

		ui.Spot.Status.Detail.Should().Be("This point is not on a street with parking rules. Put the pin on the street, where you park.");
	}
	#endregion

	#region Background Failure Tests
	/// <summary>
	/// Verifies that a check started by a fix that throws is told to the user as "can't verify" with a generic message, not the exception text.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FixReceived_CheckThrows_ShouldSayCantVerifyWithAGenericMessage()
	{
		using var ui = new UiFixture();
		ui.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
		await ui.Spot.StartTrackingAsync();

		ui.RaiseFix(ui.FixNow());

		ui.Spot.Status.Title.Should().Be("Can't check right now");
		ui.Spot.Status.Detail.Should().Be("Unexpected error.");
		ui.Spot.IsChecking.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a check started by the timer that throws is told to the user with a generic message instead of being lost.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Tick_RecheckThrows_ShouldSayCantVerifyWithAGenericMessage()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		ui.Clock.Advance(TimeSpan.FromSeconds(25));
		ui.RaiseFix(ui.FixNow());
		ui.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

		ui.Clock.Advance(TimeSpan.FromSeconds(5));

		ui.Spot.Status.Detail.Should().Be("Unexpected error.");
	}

	/// <summary>
	/// Verifies that a cancellation that is not caused by the screen going away is told to the user.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FixReceived_CheckCancelledWhileAlive_ShouldSayCantVerify()
	{
		using var ui = new UiFixture();
		var pending = HoldChecks(ui);
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());

		pending.SetCanceled();
		SpinWait.SpinUntil(() => !ui.Spot.IsChecking, TimeSpan.FromSeconds(5)).Should().BeTrue("a cancelled task runs its continuation on the thread pool");

		ui.Spot.Status.Title.Should().Be("Can't check right now");
	}

	/// <summary>
	/// Verifies that a cancellation caused by the screen going away is ignored and shows nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Dispose_CheckCancelled_ShouldShowNothing()
	{
		using var ui = new UiFixture();
		var pending = HoldChecks(ui);
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());

		ui.Spot.Dispose();
		pending.SetCanceled();

		ui.Spot.Status.Title.Should().NotBe("Can't check right now");
	}

	/// <summary>
	/// Verifies that a tick or a second disposal after the screen went away does not throw.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Dispose_ThenTickAndDisposeAgain_ShouldNotThrow()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();
		ui.Spot.Dispose();

		var act = async () =>
		{
			await ui.Spot.TickAsync().ConfigureAwait(false);
			ui.Spot.Dispose();
		};

		await act.Should().NotThrowAsync();
	}
	#endregion

	#region Pin Tests
	/// <summary>
	/// Verifies that a tap on the map stops the following, drops the pin and checks it without an accuracy.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleMapClick_WhileFollowing_ShouldStopFollowingAndCheckThePin()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.StartTrackingAsync();

		await ui.Spot.HandleMapClickAsync(new GeoPoint(50.83, 4.36));

		ui.Spot.IsTracking.Should().BeFalse();
		ui.Spot.Pin.Should().Be(new GeoPoint(50.83, 4.36));
		await ui.Tracker.Received(1).StopAsync(Arg.Any<CancellationToken>());
		await ui.Sender.Received(1).Send(Arg.Is<DecideSpotQuery>(q => q.AccuracyMeters == null), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that starting to follow drops the pin.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartTracking_WithPin_ShouldDropThePin()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		await ui.Spot.StartTrackingAsync();

		ui.Spot.Pin.Should().BeNull();
		await ui.Tracker.Received(1).StartAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Nearest Spot Tests
	/// <summary>
	/// Verifies that a paid answer in a zone starts the nearest-spot search and a free answer hides it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_PaidInZoneThenFree_ShouldSearchThenHideTheNearestSpot()
	{
		using var ui = new UiFixture();
		ui.AnswerSearches(new FreeSpot(new GeoPoint(50.8252, 4.3608), 25, "Rue Test", "Ixelles", "Rue Test, Ixelles"));
		ui.AnswerChecks(UiFixture.InZone(Verdict.Pay));

		await ui.Spot.HandleMapClickAsync(UiFixture.Here);
		ui.Nearest.State.Should().Be(NearestSpotState.Found);

		ui.AnswerChecks(UiFixture.InZone(Verdict.Free));
		await ui.Spot.HandlePinMovedAsync(UiFixture.Here);

		ui.Nearest.State.Should().Be(NearestSpotState.Hidden);
	}

	/// <summary>
	/// Verifies that a change from covered to not covered while following is not announced by the first check that shows it, and
	/// is announced once by the second.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_StatusChangesWhileFollowing_ShouldAnnounceAfterTwoChecksOnly()
	{
		using var ui = new UiFixture();
		ui.AnswerSearches();
		ui.AnswerChecks(UiFixture.InZone(Verdict.Free));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		ui.Toast.Message.Should().BeEmpty();

		ui.AnswerChecks(UiFixture.InZone(Verdict.Pay));
		ui.RaiseFix(ui.FixNow(Further(1)));
		ui.Toast.Message.Should().BeEmpty("one check is not enough: the position may only jitter");

		ui.RaiseFix(ui.FixNow(Further(2)));
		ui.Toast.Message.Should().Be("🔴 Not covered here");
	}

	/// <summary>
	/// Verifies that an answer that flips back after one check, as at a zone edge with a jittering position, is never announced.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_StatusFlipsBackAfterOneCheck_ShouldAnnounceNothing()
	{
		using var ui = new UiFixture();
		ui.AnswerSearches();
		var changes = new List<bool>();
		ui.Spot.CoverageChanged += (_, e) => changes.Add(e.Value);
		ui.AnswerChecks(UiFixture.InZone(Verdict.Free));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());

		for (var step = 1; step <= 6; step++)
		{
			ui.AnswerChecks(UiFixture.InZone(step % 2 == 1 ? Verdict.Pay : Verdict.Free));
			ui.RaiseFix(ui.FixNow(Further(step)));
		}

		changes.Should().BeEmpty();
		ui.Toast.Message.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the change raises <c>CoverageChanged</c> with <see langword="false"/> once, after the second check, and that the
	/// first answer raises nothing, so that the host vibrates only on a real change.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_StatusChangesWhileFollowing_ShouldRaiseCoverageChangedOnce()
	{
		using var ui = new UiFixture();
		ui.AnswerSearches();
		ui.AnswerChecks(UiFixture.InZone(Verdict.Free));
		var changes = new List<bool>();
		ui.Spot.CoverageChanged += (_, e) => changes.Add(e.Value);
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		changes.Should().BeEmpty();

		ui.AnswerChecks(UiFixture.InZone(Verdict.Pay));
		ui.RaiseFix(ui.FixNow(Further(1)));
		ui.RaiseFix(ui.FixNow(Further(2)));
		ui.RaiseFix(ui.FixNow(Further(3)));

		changes.Should().Equal(false);
	}

	/// <summary>
	/// Verifies that a second change within a minute waits, and is announced by the next check after the minute.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_SecondChangeWithinAMinute_ShouldWaitForTheMinute()
	{
		using var ui = new UiFixture();
		ui.AnswerSearches();
		ui.AnswerChecks(UiFixture.InZone(Verdict.Free));
		var changes = new List<bool>();
		ui.Spot.CoverageChanged += (_, e) => changes.Add(e.Value);
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		ui.AnswerChecks(UiFixture.InZone(Verdict.Pay));
		ui.RaiseFix(ui.FixNow(Further(1)));
		ui.RaiseFix(ui.FixNow(Further(2)));
		changes.Should().Equal(false);

		ui.AnswerChecks(UiFixture.InZone(Verdict.Free));
		ui.RaiseFix(ui.FixNow(Further(3)));
		ui.RaiseFix(ui.FixNow(Further(4)));
		changes.Should().Equal(false);

		ui.Clock.Advance(CoverageAnnouncer.MinimumGap);
		ui.RaiseFix(ui.FixNow(Further(5)));

		changes.Should().Equal(false, true);
	}

	/// <summary>
	/// Verifies that a change confirmed while the app is off screen is neither announced nor kept for the return.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_StatusChangesInTheBackground_ShouldAnnounceNothing()
	{
		using var ui = new UiFixture();
		ui.AnswerSearches();
		ui.AnswerChecks(UiFixture.InZone(Verdict.Free));
		var changes = new List<bool>();
		ui.Spot.CoverageChanged += (_, e) => changes.Add(e.Value);
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		ui.AnswerChecks(UiFixture.InZone(Verdict.Pay));
		await ui.Spot.PauseForBackgroundAsync();

		await ui.Spot.RecheckAsync();
		await ui.Spot.RecheckAsync();
		await ui.Spot.ResumeFromBackgroundAsync();
		ui.RaiseFix(ui.FixNow(Further(5)));
		ui.RaiseFix(ui.FixNow(Further(6)));

		changes.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the tracker stops when the app goes off screen and starts again when it comes back, and that the user is
	/// still followed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PauseAndResume_WhileFollowing_ShouldStopAndRestartTheTracker()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();
		ui.Tracker.ClearReceivedCalls();

		await ui.Spot.PauseForBackgroundAsync();

		await ui.Tracker.Received(1).StopAsync(Arg.Any<CancellationToken>());
		ui.Spot.IsTracking.Should().BeTrue();

		await ui.Spot.ResumeFromBackgroundAsync();

		await ui.Tracker.Received(1).StartAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the periodic look stops while the app is off screen: no check in the pocket.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Pause_WhileFollowing_ShouldStopThePeriodicLook()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(UiFixture.InZone(Verdict.Pay));
		await ui.Spot.StartTrackingAsync();
		ui.RaiseFix(ui.FixNow());
		await ui.Spot.PauseForBackgroundAsync();
		ui.Sender.ClearReceivedCalls();

		ui.Clock.Advance(TimeSpan.FromMinutes(2));

		await ui.Sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an app that was not following the user starts nothing when it goes off screen and comes back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PauseAndResume_NotFollowing_ShouldNotTouchTheTracker()
	{
		using var ui = new UiFixture();

		await ui.Spot.PauseForBackgroundAsync();
		await ui.Spot.ResumeFromBackgroundAsync();

		await ui.Tracker.DidNotReceive().StopAsync(Arg.Any<CancellationToken>());
		await ui.Tracker.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that following stopped by the user while the app is off screen is not resumed by the return.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Resume_AfterTheUserStoppedFollowing_ShouldNotRestartTheTracker()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();
		await ui.Spot.PauseForBackgroundAsync();
		await ui.Spot.StopTrackingAsync();
		ui.Tracker.ClearReceivedCalls();

		await ui.Spot.ResumeFromBackgroundAsync();

		await ui.Tracker.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that "Find free parking" without any position asks the user to tap the map and starts following.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FindFreeParking_NoPosition_ShouldAskForOneAndStartFollowing()
	{
		using var ui = new UiFixture();

		await ui.Spot.FindFreeParkingAsync();

		ui.Toast.Message.Should().Be("Turn on my location, or tap the map first");
		ui.Spot.IsTracking.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that "Find free parking" with a pin searches around it and asks the map to show both places.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FindFreeParking_WithPin_ShouldSearchAndAskToFitBothPlaces()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var best = new FreeSpot(new GeoPoint(50.8252, 4.3608), 25, "Rue Test", "Ixelles", "Rue Test, Ixelles");
		ui.AnswerSearches(best);
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);
		MapFitRequest? fit = null;
		ui.Spot.FitRequested += (_, e) => fit = e.Value;

		await ui.Spot.FindFreeParkingAsync();

		fit.Should().Be(new MapFitRequest(UiFixture.Here, best.Point));
	}
	#endregion

	#region Parked Place Tests
	/// <summary>
	/// Verifies that the place of a stop is checked as the position of the user when nobody is followed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CheckParkedPlace_NotFollowing_ShouldCheckThePlace()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));

		await ui.Spot.CheckParkedPlaceAsync(UiFixture.Here, 6);

		ui.Spot.Status.Title.Should().Be("Pay here");
		await ui.Sender.Received(1).Send(Arg.Is<DecideSpotQuery>(query => query.AccuracyMeters.Equals(6.0)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that nothing is checked while the user is followed, because the screen already answers for the position.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CheckParkedPlace_Following_ShouldCheckNothing()
	{
		using var ui = new UiFixture();
		await ui.Spot.StartTrackingAsync();

		await ui.Spot.CheckParkedPlaceAsync(UiFixture.Here, 6);

		await ui.Sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes every spot check wait until the test answers it.
	/// </summary>
	/// <param name="ui">The fixture whose mediator holds the checks.</param>
	/// <returns>The source that completes the held checks.</returns>
	private static TaskCompletionSource<Result<SpotDecision>> HoldChecks(UiFixture ui)
	{
		var pending = new TaskCompletionSource<Result<SpotDecision>>();
		ui.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(pending.Task);
		return pending;
	}
	#endregion
}
