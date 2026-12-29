using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Expiry;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;

namespace ParkingTracker.Application.Tests.Features.Cards.Services.Expiry;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CardExpiryReminderPlanner"/>: what a refresh schedules, removes or keeps, and that a
///              later call or a cancel wins over a refresh that is still waiting for the card.
/// </summary>
public sealed class CardExpiryReminderPlannerTests : IDisposable
{
	#region Static Instances
	/// <summary>
	/// The moment every test starts at.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2027, 1, 4, 12, 0, 0, TimeSpan.Zero);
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
	/// The clock of the planner.
	/// </summary>
	private readonly FakeTimeProvider clock = new(Now);

	/// <summary>
	/// The planner under test.
	/// </summary>
	private readonly CardExpiryReminderPlanner planner;

	/// <summary>
	/// What was scheduled, one entry per call.
	/// </summary>
	private readonly List<IReadOnlyList<ReminderAlarm>> scheduled = [];
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CardExpiryReminderPlannerTests"/> class.
	/// </summary>
	public CardExpiryReminderPlannerTests()
	{
		planner = new CardExpiryReminderPlanner(settings, alarms, clock, NullLogger<CardExpiryReminderPlanner>.Instance);
		alarms.ScheduleAsync(Arg.Do<IReadOnlyList<ReminderAlarm>>(scheduled.Add), Arg.Any<CancellationToken>()).Returns(AlarmPrecision.Exact);
	}
	#endregion

	#region Refresh Tests
	/// <summary>
	/// Verifies that a refresh replaces the reminders of the card group by the three of the saved card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_SavedCard_ShouldReplaceTheReminders()
	{
		settings.GetCardAsync().Returns(CardUntil(new DateOnly(2027, 6, 30)));

		await planner.RefreshAsync();

		await alarms.Received(1).CancelAsync(ReminderGroup.CardExpiry, Arg.Any<CancellationToken>());
		scheduled.Should().ContainSingle().Which.Select(alarm => alarm.Id).Should()
			.Equal(CardExpiryPlan.MonthBeforeId, CardExpiryPlan.WeekBeforeId, CardExpiryPlan.LastDayId);
	}

	/// <summary>
	/// Verifies that no card, or a card without an end date, only removes the reminders.
	/// </summary>
	/// <param name="hasCard">Whether a card without end date is saved.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RefreshAsync_NothingToRemind_ShouldOnlyRemove(bool hasCard)
	{
		settings.GetCardAsync().Returns(hasCard ? CardUntil(null) : null);

		await planner.RefreshAsync();

		await alarms.Received(1).CancelAsync(ReminderGroup.CardExpiry, Arg.Any<CancellationToken>());
		scheduled.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a card that cannot be read leaves the alarms alone and nothing is thrown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_ReadFails_ShouldKeepTheReminders()
	{
		settings.GetCardAsync().ThrowsAsync(new SavedDataUnreadableException("unreadable", "Test.Unreadable", false));

		var refresh = () => planner.RefreshAsync();

		await refresh.Should().NotThrowAsync();
		alarms.ReceivedCalls().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a renewed card replaces the reminders of the old one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_RenewedCard_ShouldScheduleTheNewDates()
	{
		settings.GetCardAsync().Returns(CardUntil(new DateOnly(2027, 6, 30)), CardUntil(new DateOnly(2028, 6, 30)));

		await planner.RefreshAsync();
		await planner.RefreshAsync();

		await alarms.Received(2).CancelAsync(ReminderGroup.CardExpiry, Arg.Any<CancellationToken>());
		scheduled[^1].Should().OnlyContain(alarm => alarm.At.Year == 2028);
	}

	/// <summary>
	/// Verifies that a reminder that is due keeps its alarm while the date is the same, and loses it after a change of the date.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_DueReminder_ShouldKeepItsAlarmOnlyForTheSameDate()
	{
		// The first card is planned a week ahead; the second has its week reminder today, two hours ago.
		settings.GetCardAsync().Returns(CardUntil(new DateOnly(2027, 1, 20)), CardUntil(new DateOnly(2027, 1, 11)), CardUntil(new DateOnly(2027, 1, 11)));

		await planner.RefreshAsync();
		await planner.RefreshAsync();

		await alarms.DidNotReceiveWithAnyArgs().CancelAllButAsync(default, default, default);

		await planner.RefreshAsync();

		await alarms.Received(1).CancelAllButAsync(ReminderGroup.CardExpiry, CardExpiryPlan.WeekBeforeId, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Order Tests
	/// <summary>
	/// Verifies that a later call wins over an earlier one that still waits for the card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_SlowEarlierCall_ShouldNotOverrideTheLaterOne()
	{
		var slow = new TaskCompletionSource<ParkingCard?>();
		settings.GetCardAsync().Returns(slow.Task, Task.FromResult<ParkingCard?>(CardUntil(new DateOnly(2028, 6, 30))));

		var earlier = planner.RefreshAsync();
		await planner.RefreshAsync();
		slow.SetResult(CardUntil(new DateOnly(2027, 6, 30)));
		await earlier;

		scheduled.Should().ContainSingle().Which.Should().OnlyContain(alarm => alarm.At.Year == 2028);
	}

	/// <summary>
	/// Verifies that a cancel wins over a refresh that started before it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CancelAsync_WhileARefreshWaits_ShouldWin()
	{
		var slow = new TaskCompletionSource<ParkingCard?>();
		settings.GetCardAsync().Returns(slow.Task);

		var refresh = planner.RefreshAsync();
		await planner.CancelAsync();
		slow.SetResult(CardUntil(new DateOnly(2027, 6, 30)));
		await refresh;

		await alarms.Received(1).CancelAsync(ReminderGroup.CardExpiry, Arg.Any<CancellationToken>());
		scheduled.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failure of the alarm service does not reach the caller.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CancelAsync_AlarmServiceFails_ShouldNotThrow()
	{
		alarms.CancelAsync(ReminderGroup.CardExpiry, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("alarm service"));

		var cancel = () => planner.CancelAsync();

		await cancel.Should().NotThrowAsync();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose() => planner.Dispose();
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a card with the given last valid day.
	/// </summary>
	/// <param name="validTo">The last valid day.</param>
	/// <returns>The card.</returns>
	private static ParkingCard CardUntil(DateOnly? validTo) => new("bruxelles", null, new CardPeriod(null, validTo), [], [], []);
	#endregion
}
