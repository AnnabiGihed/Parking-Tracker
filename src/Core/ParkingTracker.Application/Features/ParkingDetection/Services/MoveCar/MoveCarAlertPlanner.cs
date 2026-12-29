using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IMoveCarAlertPlanner"/> of the app (ADR-0056). Every call has a number; a short gate covers only
///              the changes of the alarms, never the network call. Once the answer is known the car is read again, and the alarms
///              change only when the car is still the same and no later call took effect, so that a clear or a newer car always wins
///              over a slow refresh, while a later call that could not check leaves an earlier good answer valid. Nothing is stored, and no log carries a position or an address.
/// </summary>
public sealed partial class MoveCarAlertPlanner : IMoveCarAlertPlanner, IDisposable
{
	#region Fields
	/// <summary>
	/// The saved settings, which hold the car.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Schedules and cancels the alerts.
	/// </summary>
	private readonly IAlarmScheduler alarms;

	/// <summary>
	/// Creates the scope that the query is sent in, because this service lives outside the scope of the web view.
	/// </summary>
	private readonly IServiceScopeFactory scopes;

	/// <summary>
	/// Clock that tells which alerts are still ahead.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<MoveCarAlertPlanner> logger;

	/// <summary>
	/// Serialises the changes of the alarms.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// The number of the latest call.
	/// </summary>
	private long lastCall;

	/// <summary>
	/// The number of the latest call that took effect: it removed the alarms or put an answer in place. Read and written in the gate.
	/// </summary>
	private long effectiveCall;

	/// <summary>
	/// The car the scheduled alarms belong to; <see langword="null"/> when there are none or the app restarted since.
	/// </summary>
	private ParkedCar? plannedFor;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="MoveCarAlertPlanner"/> class.
	/// </summary>
	/// <param name="settings">The saved settings, which hold the car.</param>
	/// <param name="alarms">Schedules and cancels the alerts.</param>
	/// <param name="scopes">Creates the scope that the query is sent in.</param>
	/// <param name="clock">Clock that tells which alerts are still ahead.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public MoveCarAlertPlanner(ISettingsStore settings, IAlarmScheduler alarms, IServiceScopeFactory scopes, TimeProvider clock, ILogger<MoveCarAlertPlanner> logger)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(alarms);
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.settings = settings;
		this.alarms = alarms;
		this.scopes = scopes;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public MoveCarPlan? CurrentPlan { get; private set; }
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? Changed;
	#endregion

	#region IMoveCarAlertPlanner Implementation
	/// <inheritdoc />
	public Task PlanAsync(ParkedCar car, SpotDecision decision, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(car);
		ArgumentNullException.ThrowIfNull(decision);
		var call = Interlocked.Increment(ref lastCall);
		return RunSafelyAsync(async () =>
		{
			await RemoveAsync(call, cancellationToken).ConfigureAwait(false);
			var planning = car.IsInCarPark ? MoveCarPlanning.NotNeeded : MoveCarPlan.From(decision, clock.GetUtcNow());
			await ApplyAsync(call, car, planning, cancellationToken).ConfigureAwait(false);
		}, cancellationToken);
	}

	/// <inheritdoc />
	public Task ReplanAsync(ParkedCar car, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(car);
		var call = Interlocked.Increment(ref lastCall);
		return RunSafelyAsync(async () =>
		{
			// A car that the server decides about may get no answer now, and then keeps the alerts it has.
			if (!car.IsInCarPark && await IsAskedAsync(cancellationToken).ConfigureAwait(false))
			{
				await RemoveOfOtherCarAsync(call, car, cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await RemoveAsync(call, cancellationToken).ConfigureAwait(false);
			}

			var planning = car.IsInCarPark ? MoveCarPlanning.NotNeeded : await DecideAsync(car, cancellationToken).ConfigureAwait(false);
			await ApplyAsync(call, car, planning, cancellationToken).ConfigureAwait(false);
		}, cancellationToken);
	}

	/// <inheritdoc />
	public Task RefreshAsync(CancellationToken cancellationToken = default)
	{
		var call = Interlocked.Increment(ref lastCall);
		return RunSafelyAsync(async () =>
		{
			// Not GetCarOrNoneAsync: a car that cannot be read is not "no car", and must not remove the alerts.
			var car = await settings.GetCarAsync().ConfigureAwait(false);
			if (car is null || car.IsInCarPark)
			{
				await RemoveAsync(call, cancellationToken).ConfigureAwait(false);
				return;
			}

			await RemoveOfOtherCarAsync(call, car, cancellationToken).ConfigureAwait(false);
			var planning = await DecideAsync(car, cancellationToken).ConfigureAwait(false);
			await ApplyAsync(call, car, planning, cancellationToken).ConfigureAwait(false);
		}, cancellationToken);
	}

	/// <inheritdoc />
	public Task CancelAsync(CancellationToken cancellationToken = default)
	{
		var call = Interlocked.Increment(ref lastCall);
		return RunSafelyAsync(() => RemoveAsync(call, cancellationToken), cancellationToken);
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
	/// Tells whether two readings are of the same parked car in the same place. The headline is left out, because it is rebuilt.
	/// </summary>
	/// <param name="first">One reading.</param>
	/// <param name="second">The other.</param>
	/// <returns><see langword="true"/> when time, point and kind of place are equal.</returns>
	private static bool IsSameCar(ParkedCar first, ParkedCar second)
	{
		return first.Time == second.Time && first.Point == second.Point && first.PlaceKind == second.PlaceKind;
	}

	/// <summary>
	/// Gets the accuracy to decide the place of a car with: none for a confirmed space or an unknown accuracy, otherwise at most
	/// <see cref="SpotDecider.MaxGpsAccuracyMetres"/>.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <returns>The accuracy in metres, or <see langword="null"/>.</returns>
	private static double? AccuracyOf(ParkedCar car)
	{
		return car.SpaceConfirmed || car.AccuracyMetres is not { } accuracy
			? null
			: Math.Min(accuracy, SpotDecider.MaxGpsAccuracyMetres);
	}

	/// <summary>
	/// Asks for the answer of the place of the car and plans from it.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <param name="cancellationToken">Cancels the query.</param>
	/// <returns>A task with the planning; "unknown" when the query failed.</returns>
	private async Task<MoveCarPlanning> DecideAsync(ParkedCar car, CancellationToken cancellationToken)
	{
		using var scope = scopes.CreateScope();
		var decider = scope.ServiceProvider.GetRequiredService<ICarDecider>();
		var decided = await decider.DecideAsync(car, AccuracyOf(car), cancellationToken).ConfigureAwait(false);
		return decided.IsAnswered ? MoveCarPlan.From(decided.Decision, clock.GetUtcNow()) : MoveCarPlanning.Unknown;
	}

	/// <summary>
	/// Says whether this phone is the second person's, so that the server is the one to ask.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the answer.</returns>
	private async Task<bool> IsAskedAsync(CancellationToken cancellationToken)
	{
		using var scope = scopes.CreateScope();
		var decider = scope.ServiceProvider.GetRequiredService<ICarDecider>();
		return await decider.ReadRoleAsync(cancellationToken).ConfigureAwait(false) == CarShareRole.Member;
	}

	/// <summary>
	/// Cancels the alarms and forgets the plan, unless a later call already took effect. Answers still on their way for earlier calls
	/// no longer count.
	/// </summary>
	/// <param name="call">The number of this call.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the alarms are cancelled.</returns>
	private async Task RemoveAsync(long call, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (effectiveCall > call)
			{
				return;
			}

			effectiveCall = call;
			await alarms.CancelAsync(ReminderGroup.PaidHours, cancellationToken).ConfigureAwait(false);
			plannedFor = null;
			CurrentPlan = null;
		}
		finally
		{
			gate.Release();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Cancels the alarms of another car than the saved one. This does not count as taking effect: the call that plans the saved car
	/// may be an earlier one, and its answer must stay valid.
	/// </summary>
	/// <param name="call">The number of this call.</param>
	/// <param name="car">The saved car.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when no alarm of another car is left.</returns>
	private async Task RemoveOfOtherCarAsync(long call, ParkedCar car, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (effectiveCall > call || plannedFor is null || IsSameCar(plannedFor, car))
			{
				return;
			}

			await alarms.CancelAsync(ReminderGroup.PaidHours, cancellationToken).ConfigureAwait(false);
			plannedFor = null;
			CurrentPlan = null;
		}
		finally
		{
			gate.Release();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Puts a planning into effect, when no later call took effect and the car is still the saved one. "Unknown"
	/// changes nothing.
	/// </summary>
	/// <param name="call">The number of this call.</param>
	/// <param name="car">The car the planning was made for.</param>
	/// <param name="planning">The planning.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the alarms follow the planning.</returns>
	private async Task ApplyAsync(long call, ParkedCar car, MoveCarPlanning planning, CancellationToken cancellationToken)
	{
		if (planning.Outcome == MoveCarPlanOutcome.Unknown)
		{
			return;
		}

		var saved = await settings.GetCarAsync().ConfigureAwait(false);
		if (saved is null || !IsSameCar(saved, car))
		{
			return;
		}

		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (effectiveCall > call)
			{
				return;
			}

			effectiveCall = call;
			CurrentPlan = null;
			plannedFor = null;
			await ReplaceAlarmsAsync(planning.Plan, saved, cancellationToken).ConfigureAwait(false);
			if (planning.Plan is { } plan)
			{
				CurrentPlan = plan;
				plannedFor = saved;
			}
		}
		finally
		{
			gate.Release();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Replaces the alarms by those of a plan. An alert that is due keeps its alarm: the phone may deliver it some minutes late.
	/// </summary>
	/// <param name="plan">The plan, or <see langword="null"/> when no alert is needed.</param>
	/// <param name="car">The car the alerts are about.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the alarms are replaced.</returns>
	private async Task ReplaceAlarmsAsync(MoveCarPlan? plan, ParkedCar car, CancellationToken cancellationToken)
	{
		// Read before the cancel, so that a request that hangs never leaves the phone without its alarms.
		var savedAt = plan is null ? null : await settings.GetSavedCarTimeWithinLimitAsync(clock, cancellationToken).ConfigureAwait(false);
		var now = clock.GetUtcNow();
		var cancelled = plan?.DueAlertId(now) is { } dueId
			? alarms.CancelAllButAsync(ReminderGroup.PaidHours, dueId, cancellationToken)
			: alarms.CancelAsync(ReminderGroup.PaidHours, cancellationToken);
		await cancelled.ConfigureAwait(false);
		if (plan is not null)
		{
			var parkedAt = savedAt is { } time && car.IsParkingOf(time) ? car.Time : (DateTimeOffset?)null;
			var reminders = MoveCarTextFormatter.Alarms(plan.Reminders(now, car.Where), CultureInfo.CurrentUICulture, parkedAt);
			_ = await alarms.ScheduleAsync(reminders, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Runs one call and logs what goes wrong, because the alerts must never break the parking, the screen or a receiver.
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
			// Only the type: a message may repeat what was asked, which holds the position.
			LogPlanningFailed(logger, exception.GetType().Name);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that planning the alerts failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="failure">The type of the failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Planning the alerts before the paid hours failed ({Failure})")]
	private static partial void LogPlanningFailed(ILogger logger, string failure);
	#endregion
}
