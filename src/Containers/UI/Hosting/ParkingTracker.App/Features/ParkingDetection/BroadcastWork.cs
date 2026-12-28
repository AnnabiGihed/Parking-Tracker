namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Limits how long a broadcast receiver waits for work that asks the network. The system gives a broadcast about ten
///              seconds before it treats the app as not responding, which is less than a slow connection may take.
/// </summary>
internal static class BroadcastWork
{
	#region Static Instances
	/// <summary>
	/// The longest wait: below the ten seconds of the system, with a margin for finishing the broadcast.
	/// </summary>
	private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(8);
	#endregion

	#region Public Methods
	/// <summary>
	/// Waits until the work ended or the limit passed. The work is not stopped at the limit: it goes on while the process lives.
	/// </summary>
	/// <param name="work">The work, which reports its own failures.</param>
	/// <returns>A task that completes at the end of the work or at the limit, also when the work failed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="work"/> is <see langword="null"/>.</exception>
	public static async Task WaitWithinLimitAsync(Task work)
	{
		ArgumentNullException.ThrowIfNull(work);

		// The timeout is an expected end here, so it is not thrown.
		await work.WaitAsync(MaxWait).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}
	#endregion
}
