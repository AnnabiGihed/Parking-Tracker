using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Services.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="MoveCarAlertPlanner"/>: what each call schedules or removes, what stays when nothing
///              can be checked, and that a later call wins over a refresh that is still waiting.
/// </summary>
public sealed class MoveCarAlertPlannerTests : IDisposable
{
	#region Static Instances
	/// <summary>
	/// Monday 16 November 2026, 06:00 in Brussels.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 16, 5, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// A car parked on the street.
	/// </summary>
	private static readonly ParkedCar Car = new(new GeoPoint(50.8250, 4.3606), Now, "Paid parking", "Rue Test", 8);
	#endregion

	#region Fields
	/// <summary>
	/// The settings substitute.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The alarm scheduler substitute.
	/// </summary>
	private readonly IAlarmScheduler alarms = Substitute.For<IAlarmScheduler>();

	/// <summary>
	/// The side of the shared car; by default sharing is not possible.
	/// </summary>
	private readonly ICarShareStore shares = Substitute.For<ICarShareStore>();

	/// <summary>
	/// The server side of a shared car.
	/// </summary>
	private readonly ICarShareClient shareClient = Substitute.For<ICarShareClient>();

	/// <summary>
	/// The mediator substitute.
	/// </summary>
	private readonly ISender sender = Substitute.For<ISender>();

	/// <summary>
	/// The provider that the planner creates its scopes from.
	/// </summary>
	private readonly ServiceProvider provider;

	/// <summary>
	/// The clock of the planner.
	/// </summary>
	private readonly FakeTimeProvider clock = new(Now);

	/// <summary>
	/// The planner under test.
	/// </summary>
	private readonly MoveCarAlertPlanner planner;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="MoveCarAlertPlannerTests"/> class with a saved car and a paid answer.
	/// </summary>
	public MoveCarAlertPlannerTests()
	{
		provider = new ServiceCollection()
			.AddSingleton(sender)
			.AddSingleton<ICarDecider>(new CarDecider(sender, shares, shareClient, Substitute.For<IClientConfigProvider>(), settings, clock))
			.BuildServiceProvider();
		planner = new MoveCarAlertPlanner(settings, alarms, provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<MoveCarAlertPlanner>.Instance);
		settings.GetCarAsync().Returns(Car);
		settings.GetSavedCarTimeAsync().Returns(Car.Time);
		Answer(Decision(Verdict.Pay));
	}
	#endregion

	#region Shared Car Tests
	/// <summary>
	/// Verifies that with the side never read the alerts are replaced as without sharing, not kept as the second person's.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReplanAsync_SideNeverRead_ShouldReplaceTheAlertsAsWithoutSharing()
	{
		await planner.PlanAsync(Car, Decision(Verdict.Pay));
		shares.IsSharingPossible.Returns(true);
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("x", "y")));
		alarms.ClearReceivedCalls();

		await planner.ReplanAsync(Car);

		await alarms.Received().CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that without an answer of the server the second person's phone keeps the alerts of the car it holds.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_MemberWithoutAnAnswer_ShouldKeepTheAlertsOfTheCar()
	{
		shares.IsSharingPossible.Returns(true);
		shares.Current.Returns(new CarShareStatus(CarShareRole.Member, null, null, "key"));
		shares.RefreshAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		shareClient.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarAnswer>(new Error("x", "y")));
		await planner.PlanAsync(Car, Decision(Verdict.Pay));
		alarms.ClearReceivedCalls();

		await planner.RefreshAsync();

		await alarms.DidNotReceive().CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
		await alarms.DidNotReceiveWithAnyArgs().ScheduleAsync(default!, default);
		await sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Plan Tests
	/// <summary>
	/// Verifies that a store that never answers keeps the alerts until the limit, then plans them without the car's time.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_CarTimeNeverAnswered_ShouldCancelOnlyAfterTheLimitAndPlanWithoutATime()
	{
		settings.GetSavedCarTimeAsync().Returns(new TaskCompletionSource<DateTimeOffset?>().Task);

		var refreshed = planner.RefreshAsync();
		await alarms.DidNotReceiveWithAnyArgs().CancelAsync(default);
		clock.Advance(TimeSpan.FromSeconds(5));
		await refreshed;

		await alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.Count > 0 && plan.All(alarm => alarm.CarParkedAt == null)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the alerts of a car the server does not hold carry no time, so that they always show.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PlanAsync_CarNotOnTheServer_ShouldPutNoTimeInTheAlerts()
	{
		settings.GetSavedCarTimeAsync().Returns((DateTimeOffset?)null);

		await planner.PlanAsync(Car, Decision(Verdict.Pay));

		await alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.All(alarm => alarm.CarParkedAt == null)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that planning removes the old alerts, then schedules seven of the paid hours group and announces the plan.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PlanAsync_PaidAnswer_ShouldReplaceTheAlertsAndKeepThePlan()
	{
		var changes = 0;
		planner.Changed += (_, _) => changes++;

		await planner.PlanAsync(Car, Decision(Verdict.Pay));

		Received.InOrder(() =>
		{
			_ = alarms.CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
			_ = alarms.CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
			_ = alarms.ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.Count == 7 && plan.All(alarm => alarm.Group == ReminderGroup.PaidHours && alarm.CarParkedAt == Car.Time)), Arg.Any<CancellationToken>());
		});
		planner.CurrentPlan!.Kind.Should().Be(MoveCarKind.Pay);
		changes.Should().BePositive();
		await alarms.DidNotReceive().CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
		await sender.DidNotReceiveWithAnyArgs().Send<SpotDecision>(default!, default);
	}

	/// <summary>
	/// Verifies that a covered or unchecked answer, or a car in a car park, only removes the old alerts.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="place">The kind of place of the car.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(Verdict.Free, ParkingPlaceKind.Street)]
	[InlineData(Verdict.CantVerify, ParkingPlaceKind.Street)]
	[InlineData(Verdict.Pay, ParkingPlaceKind.CarParkGuessed)]
	public async Task PlanAsync_NothingToWarn_ShouldOnlyRemove(Verdict verdict, ParkingPlaceKind place)
	{
		var car = Car with { PlaceKind = place };
		settings.GetCarAsync().Returns(car);

		await planner.PlanAsync(car, Decision(verdict));

		await alarms.Received().CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
		await alarms.DidNotReceiveWithAnyArgs().ScheduleAsync(default!, default);
		planner.CurrentPlan.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a replan removes the old alerts before it asks, and schedules from the answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReplanAsync_ShouldRemoveThenAskThenSchedule()
	{
		await planner.ReplanAsync(Car);

		Received.InOrder(() =>
		{
			_ = alarms.CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
			_ = sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
			_ = alarms.CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
			_ = alarms.ScheduleAsync(Arg.Any<IReadOnlyList<ReminderAlarm>>(), Arg.Any<CancellationToken>());
		});
	}
	#endregion

	#region Refresh Tests
	/// <summary>
	/// Verifies that without a car, or with the car in a car park, the alerts are removed without asking.
	/// </summary>
	/// <param name="hasCar">Whether a car is saved.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RefreshAsync_NoStreetCar_ShouldRemoveTheAlerts(bool hasCar)
	{
		settings.GetCarAsync().Returns(hasCar ? Car with { PlaceKind = ParkingPlaceKind.CarParkConfirmed } : null);

		await planner.RefreshAsync();

		await alarms.Received(1).CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
		await sender.DidNotReceiveWithAnyArgs().Send<SpotDecision>(default!, default);
	}

	/// <summary>
	/// Verifies that a failed query, an unchecked answer or a car that cannot be read leave the alerts alone.
	/// </summary>
	/// <param name="failure">What goes wrong: 0 the query, 1 the answer, 2 the store.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task RefreshAsync_CannotCheck_ShouldKeepTheAlerts(int failure)
	{
		await planner.PlanAsync(Car, Decision(Verdict.Pay));
		alarms.ClearReceivedCalls();
		switch (failure)
		{
			case 0:
				sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("Test.Failed", "Failed")));
				break;
			case 1:
				Answer(Decision(Verdict.CantVerify));
				break;
			default:
				settings.GetCarAsync().ThrowsAsync(new SavedDataUnreadableException("unreadable", "Test.Unreadable", false));
				break;
		}

		await planner.RefreshAsync();

		alarms.ReceivedCalls().Should().BeEmpty();
		planner.CurrentPlan.Should().NotBeNull();
	}

	/// <summary>
	/// Verifies that the alerts of another car are removed even when the new car cannot be checked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_OtherCarThatCannotBeChecked_ShouldRemoveTheOldAlerts()
	{
		await planner.PlanAsync(Car, Decision(Verdict.Pay));
		alarms.ClearReceivedCalls();
		settings.GetCarAsync().Returns(Car with { Time = Now.AddHours(1) });
		Answer(Decision(Verdict.CantVerify));

		await planner.RefreshAsync();

		await alarms.Received(1).CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
		planner.CurrentPlan.Should().BeNull();
	}

	/// <summary>
	/// Verifies that an answer that needs no alert removes the alerts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_NowCovered_ShouldRemoveTheAlerts()
	{
		await planner.PlanAsync(Car, Decision(Verdict.Pay));
		alarms.ClearReceivedCalls();
		Answer(Decision(Verdict.Free));

		await planner.RefreshAsync();

		await alarms.Received(1).CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
		planner.CurrentPlan.Should().BeNull();
	}

	/// <summary>
	/// Verifies that opening the app after the moment of an alert, but before the paid hours, leaves that alert scheduled: the phone may
	/// still deliver it late.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_AlertIsDue_ShouldKeepItsAlarm()
	{
		IReadOnlyList<ReminderAlarm> planned = [];
		_ = alarms.ScheduleAsync(Arg.Do<IReadOnlyList<ReminderAlarm>>(plan => planned = plan), Arg.Any<CancellationToken>());
		await planner.PlanAsync(Car, Decision(Verdict.Pay));
		var due = planned[0].Id;
		alarms.ClearReceivedCalls();
		clock.SetUtcNow(Now.AddHours(2).AddMinutes(35));

		await planner.RefreshAsync();

		await alarms.Received(1).CancelAllButAsync(ReminderGroup.PaidHours, due, Arg.Any<CancellationToken>());
		await alarms.DidNotReceiveWithAnyArgs().CancelAsync(default, default);
		planned.Should().HaveCount(6).And.NotContain(alarm => alarm.Id == due);
	}

	/// <summary>
	/// Verifies the accuracy the place of the car is decided with.
	/// </summary>
	/// <param name="accuracy">The accuracy of the car.</param>
	/// <param name="confirmed">Whether the space is confirmed.</param>
	/// <param name="expected">The accuracy asked with.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(8d, false, 8d)]
	[InlineData(null, false, null)]
	[InlineData(8d, true, null)]
	[InlineData(5000d, false, SpotDecider.MaxGpsAccuracyMetres)]
	public async Task RefreshAsync_ShouldAskWithTheAccuracyOfTheCar(double? accuracy, bool confirmed, double? expected)
	{
		settings.GetCarAsync().Returns(Car with { AccuracyMetres = accuracy, SpaceConfirmed = confirmed });

		await planner.RefreshAsync();

		await sender.Received(1).Send(Arg.Is<DecideSpotQuery>(query => Nullable.Equals(query.AccuracyMeters, expected)), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Concurrency Tests
	/// <summary>
	/// Verifies that a cancel during a refresh wins: the late answer schedules nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_OvertakenByACancel_ShouldScheduleNothing()
	{
		var answer = Delay();
		var refresh = planner.RefreshAsync();

		await planner.CancelAsync();
		answer.SetResult(Result.Success(Decision(Verdict.Pay)));
		await refresh;

		await alarms.DidNotReceiveWithAnyArgs().ScheduleAsync(default!, default);
		planner.CurrentPlan.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a newer plan during a refresh wins: the late answer does not replace it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_OvertakenByANewerPlan_ShouldKeepTheNewerPlan()
	{
		var answer = Delay();
		var refresh = planner.RefreshAsync();
		var disc = Decision(Verdict.ParkingDisc, ZoneType.Disk);

		await planner.PlanAsync(Car, disc);
		answer.SetResult(Result.Success(Decision(Verdict.Pay)));
		await refresh;

		await alarms.Received(1).ScheduleAsync(Arg.Any<IReadOnlyList<ReminderAlarm>>(), Arg.Any<CancellationToken>());
		planner.CurrentPlan!.Kind.Should().Be(MoveCarKind.Disc);
	}

	/// <summary>
	/// Verifies that a later refresh that cannot check leaves the answer of an earlier replan valid.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReplanAsync_LaterRefreshCannotCheck_ShouldStillSchedule()
	{
		var answer = Delay();
		var replan = planner.ReplanAsync(Car);
		Answer(Decision(Verdict.CantVerify));

		await planner.RefreshAsync();
		answer.SetResult(Result.Success(Decision(Verdict.Pay)));
		await replan;

		await alarms.Received(1).ScheduleAsync(Arg.Any<IReadOnlyList<ReminderAlarm>>(), Arg.Any<CancellationToken>());
		planner.CurrentPlan.Should().NotBeNull();
	}

	/// <summary>
	/// Verifies that a later refresh that did get an answer wins over the late answer of an earlier one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_LaterRefreshNeedsNoAlert_ShouldScheduleNothing()
	{
		var answer = Delay();
		var earlier = planner.RefreshAsync();
		Answer(Decision(Verdict.Free));

		await planner.RefreshAsync();
		answer.SetResult(Result.Success(Decision(Verdict.Pay)));
		await earlier;

		await alarms.DidNotReceiveWithAnyArgs().ScheduleAsync(default!, default);
	}

	/// <summary>
	/// Verifies that a car that changed while the answer was on its way gets no alert from that answer.
	/// </summary>
	/// <param name="stillSaved">Whether another car is saved instead, or none.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RefreshAsync_CarChangedMeanwhile_ShouldScheduleNothing(bool stillSaved)
	{
		var answer = Delay();
		var refresh = planner.RefreshAsync();

		settings.GetCarAsync().Returns(stillSaved ? Car with { Point = new GeoPoint(50.83, 4.37) } : null);
		answer.SetResult(Result.Success(Decision(Verdict.Pay)));
		await refresh;

		await alarms.DidNotReceiveWithAnyArgs().ScheduleAsync(default!, default);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a failure of the alarms never reaches the caller.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PlanAsync_AlarmsFail_ShouldNotThrow()
	{
		alarms.CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("alarm service"));

		var act = async () =>
		{
			await planner.PlanAsync(Car, Decision(Verdict.Pay)).ConfigureAwait(false);
			await planner.ReplanAsync(Car).ConfigureAwait(false);
			await planner.RefreshAsync().ConfigureAwait(false);
			await planner.CancelAsync().ConfigureAwait(false);
		};

		await act.Should().NotThrowAsync();
	}

	/// <summary>
	/// Verifies that the cancellation of the caller is rethrown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CancelAsync_CallerCancelled_ShouldThrow()
	{
		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		var act = () => planner.CancelAsync(source.Token);

		await act.Should().ThrowAsync<OperationCanceledException>();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		planner.Dispose();
		provider.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds an answer with a rule that is paid Monday to Saturday from 09:00.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="type">The type of the zone.</param>
	/// <returns>The answer.</returns>
	private static SpotDecision Decision(Verdict verdict, ZoneType type = ZoneType.Payable)
	{
		var days = new HashSet<DayOfWeek>(Enum.GetValues<DayOfWeek>().Where(day => day != DayOfWeek.Sunday));
		var rule = new ParkingRule(type, null, days, "09:00", "21:00", false, 1m, null, null, null);
		return new SpotDecision(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable), [], rule, null, null);
	}

	/// <summary>
	/// Makes the query answer with a decision.
	/// </summary>
	/// <param name="decision">The answer.</param>
	private void Answer(SpotDecision decision)
	{
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(decision));
	}

	/// <summary>
	/// Makes the query wait until the test gives the answer.
	/// </summary>
	/// <returns>The source of the answer.</returns>
	private TaskCompletionSource<Result<SpotDecision>> Delay()
	{
		var answer = new TaskCompletionSource<Result<SpotDecision>>();
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
		return answer;
	}
	#endregion
}
