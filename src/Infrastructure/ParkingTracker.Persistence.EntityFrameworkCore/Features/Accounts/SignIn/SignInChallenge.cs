namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.SignIn;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : A nonce the API issued for one sign-in, kept as a hash in the database so that a restart during a sign-in loses none. It
///              is a row of the persistence layer, not a domain concept: a nonce is consumed once with a single statement.
/// </summary>
public sealed class SignInChallenge
{
	#region Properties
	/// <summary>
	/// Gets the SHA-256 hash of the random, single-use nonce, 64 uppercase hexadecimal characters. The column keeps the name it had
	/// when it held the nonce itself.
	/// </summary>
	public required string Nonce { get; init; }

	/// <summary>
	/// Gets the instant after which the nonce is refused.
	/// </summary>
	public required DateTimeOffset ExpiresAtUtc { get; init; }
	#endregion
}
