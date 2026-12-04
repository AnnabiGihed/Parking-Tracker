namespace ParkingTracker.ShadowCompare.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One run of the comparison: the port the scheduler calls, so the schedule is tested without the engines.
/// </summary>
public interface IShadowRunner
{
	#region Methods
	/// <summary>
	/// Asks both engines about the points of this run and stores the comparisons.
	/// </summary>
	/// <param name="now">The moment of the run.</param>
	/// <param name="cancellationToken">Cancels the run.</param>
	/// <returns>The number of comparisons stored.</returns>
	Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken);
	#endregion
}
