using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.ViewModels.Features.Account;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The sign-in screen, which the app shows instead of the map while the phone holds no session (mandatory sign-in, stage S9,
///              ADR-0015): the app name, why a sign-in is needed, "Continue with Google" and the privacy notice. A failure is shown in
///              plain words with the way to try again: no network, no Google account, a refused sign-in, a closed chooser, and, as its own
///              message, that the app needs Google Play services. A successful sign-in shows nothing here: the saved tokens raise the
///              session-changed event of the token store, and the shell of the app swaps the screen for the map. The screen is drawn by
///              a component, so this class never references Radzen.
/// </summary>
public sealed class SignInViewModel : ViewModelBase
{
	#region Constants
#pragma warning disable S1075 // The privacy notice is a fixed public page that the Google consent screen names as well; it is not configuration.
	/// <summary>
	/// The address of the privacy notice.
	/// </summary>
	public const string PrivacyNoticeUrl = "https://parking.pivotsoftwares.com/privacy";
#pragma warning restore S1075

	/// <summary>
	/// The name of the app, as the screen shows it.
	/// </summary>
	public const string AppName = "Parking Tracker";

	/// <summary>
	/// The line under the name that says what the app does.
	/// </summary>
	public const string PurposeText = "Know in a second whether your residents' card covers the spot where you park.";

	/// <summary>
	/// Why the app asks for a sign-in.
	/// </summary>
	public const string ReasonText = "Sign in with your Google account. Your places, vehicle and card are saved to your account and follow you to a new phone.";

	/// <summary>
	/// What is shown when Google sign-in cannot run on this phone.
	/// </summary>
	public const string PlayServicesText = "Parking Tracker needs Google Play services to sign in. Install or update Google Play services on this phone, then try again.";

	/// <summary>
	/// What is shown when the server could not be reached.
	/// </summary>
	public const string NoNetworkText = "Parking Tracker could not reach the server. Check your connection and try again.";

	/// <summary>
	/// What is shown when the user closed the account chooser.
	/// </summary>
	public const string CancelledText = "Sign-in was cancelled. Sign in to continue.";

	/// <summary>
	/// What is shown when the phone has no Google account.
	/// </summary>
	public const string NoGoogleAccountText = "There is no Google account on this phone. Add one in the phone settings, then try again.";

	/// <summary>
	/// What is shown when the server refused the sign-in.
	/// </summary>
	public const string RefusedText = "The server refused the sign-in. Try again.";

	/// <summary>
	/// What is shown after any other failure.
	/// </summary>
	public const string FailedText = "Signing in did not work. Try again.";
	#endregion

	#region Fields
	/// <summary>
	/// The account, whose sign-in and owner check of the data on the phone this screen shares with the account sheet.
	/// </summary>
	private readonly AccountViewModel account;

	/// <summary>
	/// Tells whether this build and phone can sign in with Google.
	/// </summary>
	private readonly IGoogleSignIn google;

	/// <summary>
	/// Opens the privacy notice.
	/// </summary>
	private readonly ILinkLauncher launcher;

	/// <summary>
	/// The reason the last attempt failed.
	/// </summary>
	private SignInFailure failure;

	/// <summary>
	/// Whether an attempt has run, so that the Play services message is not shown as the result of one.
	/// </summary>
	private bool hasAttempted;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SignInViewModel"/> class.
	/// </summary>
	/// <param name="account">The account; its sign-in with the owner check of the phone's data is the one this screen runs.</param>
	/// <param name="google">Tells whether this build and phone can sign in with Google.</param>
	/// <param name="launcher">Opens the privacy notice.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public SignInViewModel(AccountViewModel account, IGoogleSignIn google, ILinkLauncher launcher)
	{
		ArgumentNullException.ThrowIfNull(account);
		ArgumentNullException.ThrowIfNull(google);
		ArgumentNullException.ThrowIfNull(launcher);
		this.account = account;
		this.google = google;
		this.launcher = launcher;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether a sign-in is running, so that a second tap does nothing.
	/// </summary>
	public bool IsBusy { get; private set; }

	/// <summary>
	/// Gets why the screen shows a problem: the last failure, or, before any attempt, that Google sign-in cannot run here.
	/// </summary>
	public SignInFailure Failure => !hasAttempted && !google.IsAvailable ? SignInFailure.PlayServicesUnavailable : failure;

	/// <summary>
	/// Gets the problem in plain words; empty when there is none.
	/// </summary>
	public string Message => Failure switch
	{
		SignInFailure.PlayServicesUnavailable => PlayServicesText,
		SignInFailure.NoNetwork => NoNetworkText,
		SignInFailure.Cancelled => CancelledText,
		SignInFailure.NoGoogleAccount => NoGoogleAccountText,
		SignInFailure.Refused => RefusedText,
		SignInFailure.Failed => FailedText,
		SignInFailure.OwnerUnknown => AccountViewModel.OwnerUnknownText,
		_ => string.Empty,
	};

	/// <summary>
	/// Gets the label of the button: "Continue with Google", or "Try again" after a failure.
	/// </summary>
	public string ButtonText => Failure == SignInFailure.None ? "Continue with Google" : "Try again";
	#endregion

	#region Public Methods
	/// <summary>
	/// Signs in with Google; a failure is shown in words and can be tried again.
	/// </summary>
	/// <returns>A task that completes when the attempt ended.</returns>
	public Task SignInAsync() => SignInAsync(CancellationToken.None);

	/// <summary>
	/// Signs in with Google with caller cancellation.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the attempt ended.</returns>
	public async Task SignInAsync(CancellationToken cancellationToken)
	{
		if (IsBusy)
		{
			return;
		}

		IsBusy = true;
		hasAttempted = true;
		failure = SignInFailure.None;
		NotifyChanged();
		try
		{
			var result = await account.SignInWithOwnerCheckAsync(cancellationToken).ConfigureAwait(false);
			failure = result.IsSuccess ? SignInFailure.None : FailureOf(result.Error.Code);
		}
		catch (IOException)
		{
			// The tokens could not be written to the secure storage of the phone.
			failure = SignInFailure.Failed;
		}
		finally
		{
			IsBusy = false;
			NotifyChanged();
		}
	}

	/// <summary>
	/// Opens the privacy notice in the browser.
	/// </summary>
	/// <returns>A task that completes when the browser was asked to open it.</returns>
	public async Task OpenPrivacyNoticeAsync()
	{
		_ = await launcher.OpenAsync(new Uri(PrivacyNoticeUrl)).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Maps the code of a failed sign-in to the reason the screen shows.
	/// </summary>
	/// <param name="code">The code of the failure, see <see cref="AccountErrors"/>.</param>
	/// <returns>The reason.</returns>
	private static SignInFailure FailureOf(string code) => code switch
	{
		AccountErrors.UnavailableCode => SignInFailure.PlayServicesUnavailable,
		AccountErrors.NetworkCode => SignInFailure.NoNetwork,
		AccountErrors.CancelledCode => SignInFailure.Cancelled,
		AccountErrors.NoAccountCode => SignInFailure.NoGoogleAccount,
		AccountErrors.RefusedCode => SignInFailure.Refused,
		AccountErrors.OwnerUnknownCode => SignInFailure.OwnerUnknown,
		_ => SignInFailure.Failed,
	};
	#endregion
}
