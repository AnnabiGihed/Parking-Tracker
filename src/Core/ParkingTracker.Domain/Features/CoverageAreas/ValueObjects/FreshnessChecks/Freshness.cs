using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The result of evaluating one published dataset against its maximum age: fresh, stale with its age, failing with its
///              age and the last failure, or missing. It is computed at every request and never stored, so it cannot go out of date.
/// </summary>
public sealed record Freshness
{
	#region Static Instances
	/// <summary>
	/// The freshness of a source the area never published.
	/// </summary>
	public static readonly Freshness Missing = new(FreshnessStatus.Missing, null, null);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the status of the dataset.
	/// </summary>
	public FreshnessStatus Status { get; }

	/// <summary>
	/// Gets the time since the dataset was last verified, or <see langword="null"/> when it is missing.
	/// </summary>
	public TimeSpan? Age { get; }

	/// <summary>
	/// Gets the failure of the last refresh, only when the status is <see cref="FreshnessStatus.Failing"/>.
	/// </summary>
	public FailureCode? LastFailure { get; }

	/// <summary>
	/// Gets a value indicating whether the dataset may serve a decision: only fresh data may.
	/// </summary>
	public bool IsServable => Status == FreshnessStatus.Fresh;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="Freshness"/> class.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="age">The time since the last verification.</param>
	/// <param name="lastFailure">The failure of the last refresh.</param>
	private Freshness(FreshnessStatus status, TimeSpan? age, FailureCode? lastFailure)
	{
		Status = status;
		Age = age;
		LastFailure = lastFailure;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the freshness of a dataset verified within its maximum age.
	/// </summary>
	/// <param name="age">The time since the last verification.</param>
	/// <returns>A fresh evaluation.</returns>
	public static Freshness Fresh(TimeSpan age) => new(FreshnessStatus.Fresh, age, null);

	/// <summary>
	/// Creates the freshness of a dataset older than its maximum age with no failure since its verification.
	/// </summary>
	/// <param name="age">The time since the last verification.</param>
	/// <returns>A stale evaluation.</returns>
	public static Freshness Stale(TimeSpan age) => new(FreshnessStatus.Stale, age, null);

	/// <summary>
	/// Creates the freshness of a dataset older than its maximum age whose last refresh failed.
	/// </summary>
	/// <param name="age">The time since the last verification.</param>
	/// <param name="lastFailure">The failure of the last refresh.</param>
	/// <returns>A failing evaluation.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="lastFailure"/> is <see langword="null"/>.</exception>
	public static Freshness Failing(TimeSpan age, FailureCode lastFailure)
	{
		ArgumentNullException.ThrowIfNull(lastFailure);
		return new Freshness(FreshnessStatus.Failing, age, lastFailure);
	}
	#endregion
}
