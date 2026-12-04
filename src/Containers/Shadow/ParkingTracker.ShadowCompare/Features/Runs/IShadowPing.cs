namespace ParkingTracker.ShadowCompare.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The dead-man ping after a run that succeeded.
/// </summary>
public interface IShadowPing
{
	#region Methods
	/// <summary>
	/// Sends the ping, when the check has an address; a failure never throws.
	/// </summary>
	/// <param name="cancellationToken">Cancels the ping.</param>
	/// <returns>A task that completes when the ping was sent, skipped or failed.</returns>
	Task PingAsync(CancellationToken cancellationToken);
	#endregion
}
