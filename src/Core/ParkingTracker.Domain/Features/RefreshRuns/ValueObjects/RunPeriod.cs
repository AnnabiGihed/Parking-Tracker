namespace ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : When a refresh run started and, once it finished, when it finished, both in UTC; the admin app shows the duration.
/// </summary>
public sealed record RunPeriod
{
	#region Properties
	/// <summary>
	/// Gets when the run started, in UTC.
	/// </summary>
	public DateTime StartedAtUtc { get; }

	/// <summary>
	/// Gets when the run finished, in UTC, or <see langword="null"/> while it runs.
	/// </summary>
	public DateTime? FinishedAtUtc { get; }

	/// <summary>
	/// Gets how long the run took, or <see langword="null"/> while it runs.
	/// </summary>
	public TimeSpan? Duration => FinishedAtUtc - StartedAtUtc;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RunPeriod"/> class.
	/// </summary>
	/// <param name="startedAtUtc">When the run started, in UTC.</param>
	/// <param name="finishedAtUtc">When the run finished, in UTC.</param>
	private RunPeriod(DateTime startedAtUtc, DateTime? finishedAtUtc)
	{
		StartedAtUtc = startedAtUtc;
		FinishedAtUtc = finishedAtUtc;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the period of a run that starts now.
	/// </summary>
	/// <param name="startedAt">When the run started.</param>
	/// <returns>An open period.</returns>
	public static RunPeriod StartingAt(DateTimeOffset startedAt) => new(startedAt.UtcDateTime, null);
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Closes the period.
	/// </summary>
	/// <param name="finishedAt">When the run finished.</param>
	/// <returns>The closed period; a finish before the start, after the clock was set back, is recorded as the start.</returns>
	public RunPeriod FinishingAt(DateTimeOffset finishedAt)
	{
		var finishedAtUtc = finishedAt.UtcDateTime;
		return new RunPeriod(StartedAtUtc, finishedAtUtc < StartedAtUtc ? StartedAtUtc : finishedAtUtc);
	}
	#endregion
}
