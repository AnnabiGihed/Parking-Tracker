namespace ParkingTracker.Backend.Application.Features.Accounts.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The reason codes of a refused sign-in. They go to the log only, never to the caller, and never carry the token, the
///              subject or the nonce. Which check of the token failed is in the line Pivot logs just before (ADR-0051).
/// </summary>
public static class SignInFailureReason
{
	#region Constants
	/// <summary>
	/// The request carried no token, or one too long to be an ID token.
	/// </summary>
	public const string TokenMissing = "token.missing";

	/// <summary>
	/// The token or its nonce did not pass the check of Google sign-ins.
	/// </summary>
	public const string TokenRefused = "token.refused";

	/// <summary>
	/// The account or its session could not be saved.
	/// </summary>
	public const string SaveFailed = "save.failed";

	/// <summary>
	/// A hash did not have the expected shape; a defect of the host configuration or code.
	/// </summary>
	public const string HashInvalid = "hash.invalid";
	#endregion
}
