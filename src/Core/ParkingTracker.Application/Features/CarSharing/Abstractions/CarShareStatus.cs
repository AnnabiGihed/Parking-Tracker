namespace ParkingTracker.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the server says about the shared car of the account (ADR-0058). Kept in memory only.
/// </summary>
/// <param name="Role">The side the account is on.</param>
/// <param name="JoinedOn">The day the second account joined, or <see langword="null"/> without a share.</param>
/// <param name="CodeExpiresAt">When an offered code stops working, or <see langword="null"/> without an open code.</param>
/// <param name="ShareKey">An opaque value of the share, another for another share; <see langword="null"/> without one.</param>
public sealed record CarShareStatus(CarShareRole Role, DateOnly? JoinedOn, DateTimeOffset? CodeExpiresAt, string? ShareKey = null)
{
	#region Properties
	/// <summary>
	/// Gets a value indicating whether two accounts use one car.
	/// </summary>
	public bool IsShared => Role != CarShareRole.None;
	#endregion
}
