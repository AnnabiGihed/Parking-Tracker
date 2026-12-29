using System.Globalization;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Expiry;

namespace ParkingTracker.Application.Features.Cards.Services.Expiry;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ICardExpiryReminderPlanner"/> of the app. Every call has a number; a short gate covers only the
///              changes of the alarms, never the reading of the card, so that a sign-out or a newer card always wins over a slow
///              refresh, while a later call that could not read leaves an earlier good answer valid. No log carries card data.
/// </summary>
public sealed partial class CardExpiryReminderPlanner : ICardExpiryReminderPlanner, IDisposable
{
	#region Fields
	/// <summary>
	/// The saved settings, which hold the card.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Schedules and cancels the reminders.
	/// </summary>
	private readonly IAlarmScheduler alarms;

	/// <summary>
	/// Clock that tells which reminders are still ahead.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<CardExpiryReminderPlanner> logger;

	/// <summary>
	/// Serialises the changes of the alarms.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// The number of the latest call.
	/// </summary>
	private long lastCall;

	/// <summary>
	/// The number of the latest call that took effect. Read and written in the gate.
	/// </summary>
	private long effectiveCall;

	/// <summary>
	/// The last valid day the alarms were planned for; <see langword="null"/> when there are none or the app restarted since.
	/// Read and written in the gate.
	/// </summary>
	private DateOnly? plannedValidTo;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CardExpiryReminderPlanner"/> class.
	/// </summary>
	/// <param name="settings">The saved settings, which hold the card.</param>
	/// <param name="alarms">Schedules and cancels the reminders.</param>
	/// <param name="clock">Clock that tells which reminders are still ahead.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CardExpiryReminderPlanner(ISettingsStore settings, IAlarmScheduler alarms, TimeProvider clock, ILogger<CardExpiryReminderPlanner> logger)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(alarms);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.settings = settings;
		this.alarms = alarms;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region ICardExpiryReminderPlanner Implementation
	/// <inheritdoc />
	public Task RefreshAsync(CancellationToken cancellationToken = default)
	{
		var call = Interlocked.Increment(ref lastCall);
		return RunSafelyAsync(async () =>
		{
			// Not GetCardOrNoneAsync: a card that cannot be read is not "no card", and must not remove the reminders.
			var card = await settings.GetCardAsync().ConfigureAwait(false);
			var plan = CardExpiryPlan.From(card?.Period, clock.GetUtcNow());
			await ReplaceAsync(call, plan, card?.Period.ValidTo, cancellationToken).ConfigureAwait(false);
		}, cancellationToken);
	}

	/// <inheritdoc />
	public Task CancelAsync(CancellationToken cancellationToken = default)
	{
		var call = Interlocked.Increment(ref lastCall);
		return RunSafelyAsync(() => ReplaceAsync(call, CardExpiryPlan.From(null, clock.GetUtcNow()), null, cancellationToken), cancellationToken);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		gate.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Replaces the alarms by those of a plan, unless a later call already took effect.
	/// </summary>
	/// <param name="call">The number of this call.</param>
	/// <param name="plan">The plan.</param>
	/// <param name="validTo">The last valid day the plan was made for.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the alarms follow the plan.</returns>
	private async Task ReplaceAsync(long call, CardExpiryPlan plan, DateOnly? validTo, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (effectiveCall > call)
			{
				return;
			}

			effectiveCall = call;

			// A reminder that is due keeps its alarm, which the phone may deliver late. After a change of the date the alarm under
			// that id belongs to the old date, so it goes too.
			var cancelled = plan.DueId is { } dueId && (plannedValidTo is null || plannedValidTo == validTo)
				? alarms.CancelAllButAsync(ReminderGroup.CardExpiry, dueId, cancellationToken)
				: alarms.CancelAsync(ReminderGroup.CardExpiry, cancellationToken);
			await cancelled.ConfigureAwait(false);
			plannedValidTo = validTo;
			if (plan.Reminders.Count > 0)
			{
				var reminders = CardExpiryTextFormatter.Alarms(plan.Reminders, CultureInfo.CurrentUICulture);
				_ = await alarms.ScheduleAsync(reminders, cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			gate.Release();
		}
	}

	/// <summary>
	/// Runs one call and logs what goes wrong, because the reminders must never break the screen or a receiver.
	/// </summary>
	/// <param name="work">The call.</param>
	/// <param name="cancellationToken">The token of the caller, whose cancellation is rethrown.</param>
	/// <returns>A task that completes when the call ended or its failure was logged.</returns>
	/// <exception cref="OperationCanceledException">The caller cancelled.</exception>
	private async Task RunSafelyAsync(Func<Task> work, CancellationToken cancellationToken)
	{
		try
		{
			await work().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			// Only the type: a message may repeat what was read, which holds the card.
			LogPlanningFailed(logger, exception.GetType().Name);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that planning the reminders failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="failure">The type of the failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Planning the card expiry reminders failed ({Failure})")]
	private static partial void LogPlanningFailed(ILogger logger, string failure);
	#endregion
}
