namespace ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The result of <see cref="MoveCarPlan.From"/>: the outcome and, only when it is <see cref="MoveCarPlanOutcome.Planned"/>,
///              the plan.
/// </summary>
/// <param name="Outcome">How the planning ended.</param>
/// <param name="Plan">The plan, or <see langword="null"/> when the outcome is not <see cref="MoveCarPlanOutcome.Planned"/>.</param>
public sealed record MoveCarPlanning(MoveCarPlanOutcome Outcome, MoveCarPlan? Plan)
{
	#region Static Instances
	/// <summary>
	/// No alert is needed.
	/// </summary>
	public static readonly MoveCarPlanning NotNeeded = new(MoveCarPlanOutcome.NotNeeded, null);

	/// <summary>
	/// The rules could not be checked.
	/// </summary>
	public static readonly MoveCarPlanning Unknown = new(MoveCarPlanOutcome.Unknown, null);
	#endregion
}
