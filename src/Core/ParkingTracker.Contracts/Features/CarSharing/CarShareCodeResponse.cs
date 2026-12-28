namespace ParkingTracker.Contracts.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A new code to share the car. The server keeps only its hash, so it is answered once.
/// </summary>
/// <param name="Code">The code, as <c>XXXX-XXXX</c>.</param>
/// <param name="ExpiresAt">From when it is refused.</param>
public sealed record CarShareCodeResponse(string Code, DateTimeOffset ExpiresAt)
{
	#region Overrides
	/// <summary>
	/// Names the response without the code, which never belongs in a log.
	/// </summary>
	/// <returns>The name of the type.</returns>
	public override string ToString() => nameof(CarShareCodeResponse);
	#endregion
}
