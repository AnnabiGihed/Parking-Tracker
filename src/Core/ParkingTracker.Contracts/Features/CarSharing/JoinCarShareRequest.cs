namespace ParkingTracker.Contracts.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Joins the car of the account that made a code. The code travels in the body only.
/// </summary>
/// <param name="Code">The code as it was typed; case, spaces and the hyphen do not count.</param>
public sealed record JoinCarShareRequest(string Code)
{
	#region Overrides
	/// <summary>
	/// Names the request without the code, which never belongs in a log.
	/// </summary>
	/// <returns>The name of the type.</returns>
	public override string ToString() => nameof(JoinCarShareRequest);
	#endregion
}
