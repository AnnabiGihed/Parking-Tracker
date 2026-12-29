using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarDecider"/> and <see cref="SharedCarDecision"/>: who decides about the parked car, which answer
///              of the server is used, and what an answer is turned into.
/// </summary>
public sealed class CarDeciderTests
{
	#region Static Instances
	/// <summary>
	/// The moment of the tests: Tuesday 17 November 2026, 10:00 UTC, 11:00 in Brussels.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// The car of this phone.
	/// </summary>
	private static readonly ParkedCar Car = new(new GeoPoint(50.8265, 4.3650), Now.AddMinutes(-5), string.Empty, string.Empty, 8);

	/// <summary>
	/// A rule paid every day from 9 to 18.
	/// </summary>
	private static readonly ParkingRule Rule = new(ZoneType.Payable, null, new HashSet<DayOfWeek>(Enum.GetValues<DayOfWeek>()), "09:00", "18:00", false, 1m, null, null, null);
	#endregion

	#region Fields
	/// <summary>
	/// The mediator substitute.
	/// </summary>
	private readonly ISender sender = Substitute.For<ISender>();

	/// <summary>
	/// The settings substitute.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(Now);
	#endregion

	#region Decide Tests
	/// <summary>
	/// Verifies that the owner and an account without a share decide with their own card and ask the server nothing.
	/// </summary>
	/// <param name="role">The side.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(CarShareRole.None)]
	[InlineData(CarShareRole.Owner)]
	public async Task Decide_OwnCard_ShouldSendTheQuery(CarShareRole role)
	{
		var setup = Build(role);
		var decision = SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.PayZone));
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(decision));

		var decided = await setup.Decider.DecideAsync(Car, 8);

		decided.Should().Be(new CarDecision(decision, true));
		await setup.Client.DidNotReceiveWithAnyArgs().GetAnswerAsync(default);
	}

	/// <summary>
	/// Verifies that with the side never read, a place that only the own card makes free is not shown as free, without a word of sharing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Decide_SideNotKnownFreeByTheCard_ShouldNotShowItAsFree()
	{
		var setup = Build(null);
		AnswerOwn(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.WholeStreet)));

		var decided = await setup.Decider.DecideAsync(Car, 8);

		decided.IsAnswered.Should().BeFalse();
		decided.Decision.Verdict.Should().Be(Verdict.CantVerify);
		decided.Decision.Reason.Code.Should().Be(ReasonCode.ConnectionLost);
	}

	/// <summary>
	/// Verifies that with the side never read, every other decision of the own card is shown as usual.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="verdict">The verdict.</param>
	/// <param name="code">The reason.</param>
	[Theory]
	[InlineData(Verdict.Free, ReasonCode.FreeZone)]
	[InlineData(Verdict.Pay, ReasonCode.PayZone)]
	[InlineData(Verdict.FreeNow, ReasonCode.NoNeedToPay)]
	public async Task Decide_SideNotKnownNotFreeByTheCard_ShouldShowTheOwnDecision(Verdict verdict, ReasonCode code)
	{
		var setup = Build(null);
		var own = SpotDecision.Create(verdict, DecisionReason.Of(code));
		AnswerOwn(own);

		(await setup.Decider.DecideAsync(Car, 8)).Should().Be(new CarDecision(own, true));
	}

	/// <summary>
	/// Verifies that the second person's decision is the answer of the server, without a zone or a card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Decide_Member_ShouldUseTheAnswerOfThisParking()
	{
		var setup = Build(CarShareRole.Member);
		setup.Client.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Answer(Car.Time)));

		var decided = await setup.Decider.DecideAsync(Car, 8);

		decided.IsAnswered.Should().BeTrue();
		decided.Decision.Verdict.Should().Be(Verdict.Pay);
		decided.Decision.TariffRule.Should().Be(Rule);
		decided.Decision.Zone.Should().BeNull();
		decided.Decision.Reason.Code.Should().Be(ReasonCode.SharedPaidUntil);
		decided.Decision.Notes.Select(note => note.Code).Should().Equal(ReasonCode.SharedRoadworks);
		await sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that without an answer nothing is decided, so that nothing reads as free.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Decide_MemberWithoutAnAnswer_ShouldSayItCouldNotCheck()
	{
		var setup = Build(CarShareRole.Member);

		ShouldNotBeChecked(await setup.Decider.DecideAsync(Car, 8));
	}

	/// <summary>
	/// Verifies that an answer about another parking is not used, and that the question is put once more for the same car only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Decide_MemberAnswerOfAnotherParking_ShouldAskOnceMoreAndGiveUp()
	{
		var setup = Build(CarShareRole.Member);
		settings.GetCarAsync().Returns(Car);
		setup.Client.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Answer(Car.Time.AddHours(-1))));

		var decided = await setup.Decider.DecideAsync(Car, 8);

		ShouldNotBeChecked(decided);
		await settings.Received(1).GetCarAsync();
		await setup.Client.Received(2).GetAnswerAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the second answer for the same car is used.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Decide_MemberSecondAnswerOfThisCar_ShouldUseIt()
	{
		var setup = Build(CarShareRole.Member);
		settings.GetCarAsync().Returns(Car);
		setup.Client.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Answer(Car.Time.AddHours(-1))), Result.Success(Answer(Car.Time)));

		(await setup.Decider.DecideAsync(Car, 8)).IsAnswered.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the answer about a car parked meanwhile is never given as the decision of the car that was asked about.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Decide_MemberCarChangedMeanwhile_ShouldNotUseTheAnswerOfTheOtherCar()
	{
		var setup = Build(CarShareRole.Member);
		var newer = Car with { Time = Now };
		settings.GetCarAsync().Returns(newer);
		setup.Client.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Answer(newer.Time)));

		ShouldNotBeChecked(await setup.Decider.DecideAsync(Car, 8));
		await setup.Client.Received(1).GetAnswerAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an answer that does not come is given up after the limit, and its request left running.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Decide_MemberAnswerThatHangs_ShouldGiveUpWithoutCancellingTheRequest()
	{
		var setup = Build(CarShareRole.Member);
		var sent = CancellationToken.None;
		var answer = new TaskCompletionSource<Result<CarAnswer>>();
		setup.Client.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(call =>
		{
			sent = call.Arg<CancellationToken>();
			return answer.Task;
		});
		using var caller = new CancellationTokenSource();

		var deciding = setup.Decider.DecideAsync(Car, 8, caller.Token);
		deciding.IsCompleted.Should().BeFalse();
		clock.Advance(CarDecider.ReadLimit);

		ShouldNotBeChecked(await deciding);
		sent.Should().Be(caller.Token);
		sent.IsCancellationRequested.Should().BeFalse();
		answer.Task.IsCompleted.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a background process loads the configuration first, and that a side read that hangs is left after the limit.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadRole_ReadThatHangs_ShouldKeepTheLastSideAfterTheLimit()
	{
		var setup = Build(CarShareRole.Member);
		setup.Store.RefreshAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(new TaskCompletionSource<Result>().Task);

		var read = setup.Decider.ReadRoleAsync();
		read.IsCompleted.Should().BeFalse();
		clock.Advance(CarDecider.ReadLimit);

		(await read).Should().Be(CarShareRole.Member);
		await setup.Config.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an app that ran since before sharing was switched on learns it before it takes the car for its own, and that a
	/// fresh answer of the server is not asked for again.
	/// </summary>
	/// <param name="isFresh">Whether the server said a short time ago what it offers.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReadRole_SwitchedOnMeanwhile_ShouldAskOnlyWhenTheOfferIsOld(bool isFresh)
	{
		var setup = Build(CarShareRole.None);
		setup.Store.IsOfferFresh.Returns(isFresh);
		setup.Config.When(config => config.RefreshAsync(Arg.Any<CancellationToken>())).Do(_ => setup.Store.IsSharingPossible.Returns(true));
		setup.Store.When(store => store.RefreshAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())).Do(_ => setup.Store.Current.Returns(new CarShareStatus(CarShareRole.Member, null, null)));

		(await setup.Decider.ReadRoleAsync()).Should().Be(isFresh ? CarShareRole.None : CarShareRole.Member);
	}

	/// <summary>
	/// Verifies that a signed-out phone has no share, so that everything stays as it is without one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadRole_SignedOut_ShouldHaveNoShare()
	{
		var setup = Build(null);
		setup.Store.RefreshAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error(AccountErrors.NotSignedInCode, "Signed out.")));

		(await setup.Decider.ReadRoleAsync()).Should().Be(CarShareRole.None);
	}
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that the answer gives the alerts its rule, and outside paid hours says when they start again.
	/// </summary>
	[Fact]
	public void From_AnswerOutsidePaidHours_ShouldPlanAlertsAndSayWhenPayingStarts()
	{
		var night = new DateTimeOffset(2026, 11, 17, 20, 0, 0, TimeSpan.Zero);

		var decision = SharedCarDecision.From(Answer(Car.Time), night);

		decision.Reason.Code.Should().Be(ReasonCode.SharedAnswerNext);
		MoveCarPlan.From(decision, night).Outcome.Should().Be(MoveCarPlanOutcome.Planned);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the decision with the own card answer.
	/// </summary>
	/// <param name="decision">The answer.</param>
	private void AnswerOwn(SpotDecision decision) => sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(decision));

	/// <summary>
	/// Builds a paid answer with a roadworks caution and a caution this version does not know.
	/// </summary>
	/// <param name="parkedAt">When the car of the answer was parked.</param>
	/// <returns>The answer.</returns>
	private static CarAnswer Answer(DateTimeOffset parkedAt) => new(parkedAt, Verdict.Pay, null, Rule, ["Roadworks", "Later"]);

	/// <summary>
	/// Asserts that nothing was checked.
	/// </summary>
	/// <param name="decided">The decision.</param>
	private static void ShouldNotBeChecked(CarDecision decided)
	{
		decided.IsAnswered.Should().BeFalse();
		decided.Decision.Verdict.Should().Be(Verdict.CantVerify);
		decided.Decision.Reason.Code.Should().Be(ReasonCode.SharedNotChecked);
	}

	/// <summary>
	/// Builds the decider of one side.
	/// </summary>
	/// <param name="role">The side.</param>
	/// <returns>The setup.</returns>
	private SharedCarSetup Build(CarShareRole? role) => new(role, settings, sender, clock);
	#endregion
}
