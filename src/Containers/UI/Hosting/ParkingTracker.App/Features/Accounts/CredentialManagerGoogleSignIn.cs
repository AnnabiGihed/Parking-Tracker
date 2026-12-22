using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Authentication.Google.Android;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.App.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The <see cref="IGoogleSignIn"/> of the phone (ADR-0014): hands the current activity and the nonce of the server to Pivot's
///              <see cref="AndroidGoogleSignIn"/>, which asks Android Credential Manager for a Google ID token for the Web client ID of the
///              build, and maps its failures to the account errors the screens know. A cancel, a phone without a Google account and every
///              other error are three distinct failures. The ID token is passed on and never logged. Without a Web client ID (a build that
///              overrides it empty), sign-in is unavailable.
/// </summary>
/// <remarks>This class depends on Android and Google Play services, so it cannot be unit-tested on a PC; the session client that uses it is tested over a substitute, and signing in on the phone covers the chooser.</remarks>
public sealed partial class CredentialManagerGoogleSignIn : IGoogleSignIn
{
	#region Constants
	/// <summary>
	/// The error code of Pivot for a chooser the user left.
	/// </summary>
	private const string CancelledCode = "Google.SignInCancelled";

	/// <summary>
	/// The error code of Pivot for a phone without a Google account.
	/// </summary>
	private const string NoCredentialCode = "Google.NoCredential";
	#endregion

	#region Fields
	/// <summary>
	/// The Google sign-in of Pivot, or <see langword="null"/> when the build has no Web client ID, which Pivot refuses.
	/// </summary>
	private readonly AndroidGoogleSignIn? googleSignIn;

	/// <summary>
	/// The log, where the code of a failure is reported (never a token).
	/// </summary>
	private readonly ILogger<CredentialManagerGoogleSignIn> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CredentialManagerGoogleSignIn"/> class.
	/// </summary>
	/// <param name="webClientId">The Web client ID of the Google project of this build, or empty when the build has none.</param>
	/// <param name="logger">The log, where the code of a failure is reported.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public CredentialManagerGoogleSignIn(string webClientId, ILogger<CredentialManagerGoogleSignIn> logger)
	{
		ArgumentNullException.ThrowIfNull(webClientId);
		ArgumentNullException.ThrowIfNull(logger);
		googleSignIn = webClientId.Length > 0 ? new AndroidGoogleSignIn(webClientId) : null;
		this.logger = logger;
	}
	#endregion

	#region IGoogleSignIn Implementation
	/// <inheritdoc />
	public bool IsAvailable => googleSignIn is not null;

	/// <inheritdoc />
	public async Task<Result<string>> SignInAsync(string nonce, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(nonce);
		var activity = Platform.CurrentActivity;
		if (googleSignIn is null || activity is null)
		{
			return Result.Failure<string>(AccountErrors.Unavailable());
		}

		var result = await googleSignIn.SignInAsync(activity, nonce, cancellationToken).ConfigureAwait(false);
		return result.IsSuccess ? result : Result.Failure<string>(FailureOf(result.Error));
	}

	/// <inheritdoc />
	public async Task ClearStateAsync(CancellationToken cancellationToken = default)
	{
		var activity = Platform.CurrentActivity;
		if (googleSignIn is null || activity is null)
		{
			return;
		}

		var result = await googleSignIn.ClearCredentialStateAsync(activity, cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			LogClearFailed(logger, result.Error.Code);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Maps a failure of Pivot to the account error the screens know.
	/// </summary>
	/// <param name="error">The error of Pivot.</param>
	/// <returns>Cancelled when the user left, no account when the phone has none, unavailable otherwise.</returns>
	private Error FailureOf(Error error)
	{
		switch (error.Code)
		{
			case CancelledCode:
				return AccountErrors.Cancelled();
			case NoCredentialCode:
				return AccountErrors.NoAccount();
			default:
				LogSignInFailed(logger, error.Code);
				return AccountErrors.Unavailable();
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a failure that is neither a cancel nor a missing account; only the error code, never a message that could hold a credential.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="errorCode">The error code of Pivot.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Google sign-in failed with {ErrorCode}")]
	private static partial void LogSignInFailed(ILogger logger, string errorCode);

	/// <summary>
	/// Logs that the credential state could not be cleared at sign-out.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="errorCode">The error code of Pivot.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Clearing the Google credential state failed with {ErrorCode}")]
	private static partial void LogClearFailed(ILogger logger, string errorCode);
	#endregion
}
