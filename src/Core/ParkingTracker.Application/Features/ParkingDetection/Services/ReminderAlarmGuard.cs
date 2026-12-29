using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;

namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides, when the alarm of a parking reminder rings, whether it still concerns the saved car, which may have been left
///              or parked anew from another phone since the alarm was set. It stays silent only when the saved car is read and is gone
///              or was parked later; a timer reminder of an earlier parking still shows while a timer is saved, because the session
///              kept it on the newer one. In every doubt the reminder shows, because a reminder for nothing costs less than a silent one.
///              An alarm carries the car's time only when the server held that car, so finding none means it was removed. It trusts the copy of the car that the store holds, also a recent one
///              served without asking the server: the alarm was planned from that copy or an older one, so it is never older than the alarm.
/// </summary>
public sealed partial class ReminderAlarmGuard
{
	#region Fields
	/// <summary>
	/// The saved settings, which hold the car.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Clock that times the wait.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ReminderAlarmGuard> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReminderAlarmGuard"/> class.
	/// </summary>
	/// <param name="settings">The saved settings, which hold the car.</param>
	/// <param name="clock">Clock that times the wait.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ReminderAlarmGuard(ISettingsStore settings, TimeProvider clock, ILogger<ReminderAlarmGuard> logger)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.settings = settings;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether the reminder about the car parked at <paramref name="carParkedAt"/> is to be shown.
	/// </summary>
	/// <param name="carParkedAt">
	/// When that car was parked, or <see langword="null"/> for a reminder about no car or an alarm set by an earlier version.
	/// </param>
	/// <param name="group">The group of the reminder.</param>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>
	/// A task with <see langword="false"/> only when the car and the timer were read within 5 seconds and the car is gone, or was
	/// parked later and, for a timer reminder, no timer is saved.
	/// </returns>
	/// <exception cref="OperationCanceledException">The caller cancelled.</exception>
	public async Task<bool> ShouldShowAsync(DateTimeOffset? carParkedAt, ReminderGroup group, CancellationToken cancellationToken = default)
	{
		if (carParkedAt is not { } parkedAt)
		{
			return true;
		}

		try
		{
			var saved = await settings.GetParkingAsync().WaitAsync(SettingsStoreExtensions.AlarmReadLimit, clock, cancellationToken).ConfigureAwait(false);
			return saved.Car is { } car && (!car.IsParkedAfter(parkedAt) || (group == ReminderGroup.Timer && saved.Timer is not null));
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			// A reminder that may be wrong is better than a fine; only the type is logged, because a message may hold the position.
			LogCarNotRead(logger, exception.GetType().Name);
			return true;
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that the car could not be read for a reminder.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="failure">The type of the failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The car could not be read for a reminder, which is shown ({Failure})")]
	private static partial void LogCarNotRead(ILogger logger, string failure);
	#endregion
}
