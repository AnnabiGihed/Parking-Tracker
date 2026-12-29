using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.Application.Features.Shared.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Reads of the settings store for the callers that only decide what to show and never give a verdict about a spot:
///              a card, car or timer that cannot be read counts as "none" for them, so that the welcome screen, the map layers and
///              the alarm restore keep working. The spot check, the parked-car alert and the card line do not use these: they call
///              the port itself and must tell the user that the saved data cannot be read (<see cref="SavedDataUnreadableException"/>).
///              It also holds the time limit of the reads around the alarms, where a slow answer must never cost a reminder.
/// </summary>
public static class SettingsStoreExtensions
{
	#region Static Instances
	/// <summary>
	/// The longest wait for the store when an alarm depends on the answer: a broadcast has about ten seconds in all.
	/// </summary>
	public static readonly TimeSpan AlarmReadLimit = TimeSpan.FromSeconds(5);
	#endregion

	#region Public Methods
	/// <summary>
	/// Gets when the server's car was parked, for the alarms about it, waiting at most <see cref="AlarmReadLimit"/>. Without an
	/// answer the alarms carry no time and always show.
	/// </summary>
	/// <param name="settings">The settings store.</param>
	/// <param name="clock">Clock that times the wait.</param>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>A task with the moment, or <see langword="null"/> without one, after a failure or after the limit.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The caller cancelled.</exception>
	public static async Task<DateTimeOffset?> GetSavedCarTimeWithinLimitAsync(this ISettingsStore settings, TimeProvider clock, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(clock);
		try
		{
			return await settings.GetSavedCarTimeAsync().WaitAsync(AlarmReadLimit, clock, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			return null;
		}
	}

	/// <summary>
	/// Gets the saved card, or <see langword="null"/> when none is saved or it cannot be read.
	/// </summary>
	/// <param name="settings">The settings store.</param>
	/// <returns>A task with the card, or <see langword="null"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
	public static async Task<ParkingCard?> GetCardOrNoneAsync(this ISettingsStore settings)
	{
		ArgumentNullException.ThrowIfNull(settings);
		try
		{
			return await settings.GetCardAsync().ConfigureAwait(false);
		}
		catch (SavedDataUnreadableException)
		{
			return null;
		}
	}

	/// <summary>
	/// Gets the saved parked car, or <see langword="null"/> when none is saved or it cannot be read.
	/// </summary>
	/// <param name="settings">The settings store.</param>
	/// <returns>A task with the car, or <see langword="null"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
	public static async Task<ParkedCar?> GetCarOrNoneAsync(this ISettingsStore settings)
	{
		ArgumentNullException.ThrowIfNull(settings);
		try
		{
			return await settings.GetCarAsync().ConfigureAwait(false);
		}
		catch (SavedDataUnreadableException)
		{
			return null;
		}
	}

	/// <summary>
	/// Gets the saved timer, or <see langword="null"/> when none is saved or it cannot be read.
	/// </summary>
	/// <param name="settings">The settings store.</param>
	/// <returns>A task with the timer, or <see langword="null"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
	public static async Task<ParkingTimer?> GetTimerOrNoneAsync(this ISettingsStore settings)
	{
		ArgumentNullException.ThrowIfNull(settings);
		try
		{
			return await settings.GetTimerAsync().ConfigureAwait(false);
		}
		catch (SavedDataUnreadableException)
		{
			return null;
		}
	}
	#endregion
}
