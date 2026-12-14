namespace ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the lock that lets one API instance at a time run the account maintenance pass (ADR-0043): the pass splits and
///              reduces profiles, so two instances working on the same rows would only collide. The lock lives in the database, so it
///              holds across instances, and it is released when the holder is disposed or its connection is lost.
/// </summary>
public interface IAccountMaintenanceLock
{
	#region Constants
	/// <summary>
	/// The key of the advisory lock in the database, one number for the whole maintenance pass.
	/// </summary>
	const long LockKey = 7_105_001_043;
	#endregion

	#region Methods
	/// <summary>
	/// Tries to take the lock without waiting.
	/// </summary>
	/// <param name="cancellationToken">Cancels the attempt.</param>
	/// <returns>The holder to dispose when the pass ends, or <see langword="null"/> when another instance holds the lock.</returns>
	Task<IAsyncDisposable?> TryAcquireAsync(CancellationToken cancellationToken);
	#endregion
}
