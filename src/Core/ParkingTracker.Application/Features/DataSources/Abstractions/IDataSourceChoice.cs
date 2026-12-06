namespace ParkingTracker.Application.Features.DataSources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Says which path the decision that is running now reads its sources from. The state follows the asynchronous flow of the
///              decision, not the dependency scope, because the map asks several decisions at once in one scope and the official-list
///              check is shared by all of them. Outside any decision <see cref="Current"/> is <see langword="null"/> and a source client
///              follows the mode of the server on its own.
/// </summary>
public interface IDataSourceChoice
{
	#region Properties
	/// <summary>
	/// Gets the attempt of the decision running in this flow, or <see langword="null"/> when none runs.
	/// </summary>
	DataSourceAttempt? Current { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Starts an attempt on a path for the rest of this flow; disposing it restores the attempt that was active before.
	/// </summary>
	/// <param name="path">The path the decision reads from.</param>
	/// <returns>The attempt; dispose it when the decision ended.</returns>
	DataSourceAttempt Begin(DataSourcePath path);
	#endregion
}
