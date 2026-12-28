namespace ParkingTracker.Application.Features.Cards.Services.Expiry;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps the reminders that the residents' card expires in step with the saved card. A later call wins over an
///              earlier one that is still waiting for the card. No call fails: a failure is logged and the caller goes on; only a
///              cancellation is rethrown.
/// </summary>
public interface ICardExpiryReminderPlanner
{
	#region Methods
	/// <summary>
	/// Plans again from the saved card. Without a card or an end date the reminders are removed. When the card cannot be read,
	/// the planned reminders stay.
	/// </summary>
	/// <param name="cancellationToken">Cancels the planning.</param>
	/// <returns>A task that completes when the refresh ended.</returns>
	/// <exception cref="OperationCanceledException">The refresh was cancelled.</exception>
	Task RefreshAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Removes the reminders; a refresh that started before does not put them back.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the alarms are cancelled.</returns>
	/// <exception cref="OperationCanceledException">The request was cancelled.</exception>
	Task CancelAsync(CancellationToken cancellationToken = default);
	#endregion
}
