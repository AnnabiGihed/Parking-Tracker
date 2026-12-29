namespace ParkingTracker.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A code another person can join with. It is shown once and never stored or logged.
/// </summary>
/// <param name="Code">The code.</param>
/// <param name="ExpiresAt">When it stops working.</param>
public sealed record CarShareCode(string Code, DateTimeOffset ExpiresAt)
{
	#region Overrides
	/// <summary>
	/// Names the type only, so that the code never ends up in a log.
	/// </summary>
	/// <returns>The name of the type.</returns>
	public override string ToString() => nameof(CarShareCode);
	#endregion
}
