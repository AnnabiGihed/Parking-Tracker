using System.Globalization;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.Account;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The account sheet (stage S5; the mandatory sign-in screen is stage S9): signed out it offers "Sign in with
///              Google" and shows why a sign-in failed in plain words; signed in it shows the account from the API (short id,
///              created on, last seen on, active sessions) with Sign out and Delete account, the latter after a confirm step. The
///              phone keeps no data of the account (ADR-0043), so there is nothing to bind, sync or remove: a sign-out and a deletion only
///              make the stores forget what they hold in memory and the screens read again (<see cref="AccountDataReset"/>), so that the
///              next account never sees the data of the previous one. The sheet is offered only when the build can
///              sign in with Google (<see cref="IsAvailable"/>), which every build with a Google Web client ID can. A session the
///              API ended is shown as signed out; a network error is shown and the session is kept. The sheet is drawn by a
///              <c>DialogBridge</c> through <see cref="IDialogViewModel"/>, so this class never references Radzen.
/// </summary>
public sealed class AccountViewModel : ViewModelBase, IDialogViewModel, IDisposable
{
	#region Constants
	/// <summary>
	/// The number of characters of the account id that are shown.
	/// </summary>
	public const int ShortIdLength = 8;
	#endregion

	#region Fields
	/// <summary>
	/// The account on the API.
	/// </summary>
	private readonly ISessionClient client;

	/// <summary>
	/// Tells whether this build can sign in with Google.
	/// </summary>
	private readonly IGoogleSignIn google;

	/// <summary>
	/// Shows the message after a deletion.
	/// </summary>
	private readonly ToastViewModel toast;

	/// <summary>
	/// Makes the stores forget the data of the account and the screens read again.
	/// </summary>
	private readonly AccountDataReset reset;

	/// <summary>
	/// Settles the language of the phone against the one of the account after a sign-in.
	/// </summary>
	private readonly ILanguageSync language;

	/// <summary>
	/// The one gate of the actions and of the refresh: an action waits for a running refresh, and a refresh is skipped while anything holds the gate.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// Whether an action of the user is running or waiting for the gate, so that a second tap on the same button does nothing.
	/// </summary>
	private bool isActionRunning;

	/// <summary>
	/// Whether a refresh of the state holds the gate.
	/// </summary>
	private bool isRefreshing;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountViewModel"/> class.
	/// </summary>
	/// <param name="client">The account on the API.</param>
	/// <param name="google">Tells whether this build can sign in with Google.</param>
	/// <param name="toast">Shows the message after a deletion.</param>
	/// <param name="reset">Makes the stores forget the data of the account and the screens read again.</param>
	/// <param name="language">Settles the language of the phone against the one of the account after a sign-in.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public AccountViewModel(ISessionClient client, IGoogleSignIn google, ToastViewModel toast, AccountDataReset reset, ILanguageSync language)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(google);
		ArgumentNullException.ThrowIfNull(toast);
		ArgumentNullException.ThrowIfNull(reset);
		ArgumentNullException.ThrowIfNull(language);
		this.client = client;
		this.google = google;
		this.toast = toast;
		this.reset = reset;
		this.language = language;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets what is shown when the API ended the session. Written in the language of the screen.
	/// </summary>
	public static string SessionEndedText => AccountTexts.SessionEnded;

	/// <summary>
	/// Gets the toast after the account was deleted. Written in the language of the screen.
	/// </summary>
	public static string DeletedText => AccountTexts.Deleted;

	/// <summary>
	/// Gets the title of the account in the Account tab while signed in. Written in the language of the screen.
	/// </summary>
	public static string AccountTitleText => AccountTexts.Title;

	/// <summary>
	/// Gets the text under the title while signed in and the account id is not known yet. Written in the language of the screen.
	/// </summary>
	public static string SignedInText => AccountTexts.SignedIn;

	/// <inheritdoc />
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets a value indicating whether this build can sign in with Google, so that the menu offers the sheet.
	/// </summary>
	public bool IsAvailable => google.IsAvailable;

	/// <summary>
	/// Gets a value indicating whether a call is running, so that a second tap does nothing.
	/// </summary>
	public bool IsBusy => isActionRunning || isRefreshing;

	/// <summary>
	/// Gets a value indicating whether the phone holds a session.
	/// </summary>
	public bool IsSignedIn { get; private set; }

	/// <summary>
	/// Gets the text under the title of the account: "Signed in" with the short account id once it is known.
	/// </summary>
	public string AccountText => Account is null ? SignedInText : $"{SignedInText} · {AccountIdText}";

	/// <summary>
	/// Gets a value indicating whether the sheet waits for the user to confirm the deletion of the account.
	/// </summary>
	public bool IsConfirmingDelete { get; private set; }

	/// <summary>
	/// Gets the reason the last action failed, in plain words; empty when there is none.
	/// </summary>
	public string Error { get; private set; } = string.Empty;

	/// <summary>
	/// Gets the account the API returned, or <see langword="null"/> while signed out or before it was read.
	/// </summary>
	public MeResponse? Account { get; private set; }

	/// <summary>
	/// Gets the first characters of the account id; empty while there is no account.
	/// </summary>
	public string AccountIdText => Account is null ? string.Empty : Account.AccountId.ToString("N", CultureInfo.InvariantCulture)[..ShortIdLength];

	/// <summary>
	/// Gets the day the account was created, for example "17 Nov 2026"; empty while there is no account.
	/// </summary>
	public string CreatedText => Account is null ? string.Empty : Format(Account.CreatedOn);

	/// <summary>
	/// Gets the day the account was last seen; empty while there is no account.
	/// </summary>
	public string LastSeenText => Account is null ? string.Empty : Format(Account.LastSeenOn);

	/// <summary>
	/// Gets the number of devices signed in to the account; empty while there is no account.
	/// </summary>
	public string ActiveSessionsText => Account is null ? string.Empty : Account.ActiveSessionCount.ToString(CultureInfo.InvariantCulture);
	#endregion

	#region Public Methods
	/// <summary>
	/// Opens the sheet and reads the account when the phone holds a session.
	/// </summary>
	/// <returns>A task that completes when the sheet is open and the account was read or the reason it was not was shown.</returns>
	public Task OpenAsync() => OpenAsync(CancellationToken.None);

	/// <summary>Opens the sheet and reads the account with caller cancellation.</summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the account state is shown.</returns>
	public async Task OpenAsync(CancellationToken cancellationToken)
	{
		if (IsOpen)
		{
			return;
		}

		Error = string.Empty;
		IsConfirmingDelete = false;
		IsOpen = true;
		await RunAsync(async token =>
		{
			IsSignedIn = await client.IsSignedInAsync(token).ConfigureAwait(false);
			if (IsSignedIn)
			{
				await LoadAccountAsync(token).ConfigureAwait(false);
			}

			CheckAccount(freshSignIn: false);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the signed-in state for the menu: whether the phone holds a session (a local check, no network) and, when it does and the
	/// account is not known yet, the account. A failure is not shown: the menu falls back to what it knows, and a session the API ended shows as signed out.
	/// </summary>
	/// <returns>A task that completes when the state was read.</returns>
	public Task RefreshStateAsync() => RefreshStateAsync(CancellationToken.None);

	/// <summary>Reads the signed-in state for the menu with caller cancellation.</summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the state was read.</returns>
	public async Task RefreshStateAsync(CancellationToken cancellationToken)
	{
		// A refresh gives way to everything else: it is skipped while an action runs or waits, and while another refresh runs.
		if (!IsAvailable || isActionRunning || !await gate.WaitAsync(TimeSpan.Zero, CancellationToken.None).ConfigureAwait(false))
		{
			return;
		}

		isRefreshing = true;
		NotifyChanged();
		try
		{
			IsSignedIn = await client.IsSignedInAsync(cancellationToken).ConfigureAwait(false);
			if (IsSignedIn && Account is null)
			{
				await LoadAccountQuietlyAsync(cancellationToken).ConfigureAwait(false);
			}

			if (!IsSignedIn)
			{
				Account = null;
			}

			CheckAccount(freshSignIn: false);
		}
		catch (IOException)
		{
			// The secure storage could not be read: the menu keeps what it knew, and the sheet shows the reason when it is opened.
		}
		finally
		{
			isRefreshing = false;
			_ = gate.Release();
		}

		if (!IsOpen)
		{
			Error = string.Empty;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Opens the sheet straight into the confirmation of the deletion of the account.
	/// </summary>
	/// <returns>A task that completes when the sheet is open and, for a signed-in user, asks for the confirmation.</returns>
	public async Task OpenToDeleteAsync()
	{
		await OpenAsync().ConfigureAwait(false);

		// A refresh that was running when the sheet opened may still hold the gate; the prompt must not be lost to it.
		await gate.WaitAsync().ConfigureAwait(false);
		_ = gate.Release();
		RequestDelete();
	}

	/// <inheritdoc />
	public void Close()
	{
		if (!IsOpen)
		{
			return;
		}

		IsOpen = false;
		IsConfirmingDelete = false;
		NotifyChanged();
	}

	/// <summary>
	/// Signs in with Google and then reads the account; a failure is shown in words.
	/// </summary>
	/// <returns>A task that completes when the user is signed in or the reason they are not was shown.</returns>
	public Task SignInAsync() => SignInAsync(CancellationToken.None);

	/// <summary>Signs in with Google and reads the account with caller cancellation.</summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the action finishes.</returns>
	public Task SignInAsync(CancellationToken cancellationToken)
	{
		return RunAsync(async token =>
		{
			var result = await SignInAndReadAccountAsync(token).ConfigureAwait(false);
			if (result.IsFailure)
			{
				Error = result.Error.Message;
			}
		}, cancellationToken);
	}

	/// <summary>
	/// Signs in with Google and reads the account, exactly as the account sheet does, and returns the outcome as a result for the sign-in screen.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task with the outcome; a success means the account is signed in.</returns>
	public async Task<Result> SignInWithAccountAsync(CancellationToken cancellationToken)
	{
		var outcome = Result.Failure(AccountErrors.Server());
		await RunAsync(async token => outcome = await SignInAndReadAccountAsync(token).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
		return outcome;
	}

	/// <summary>
	/// Signs this device out; the sheet shows the signed-out state and the stores forget the data of the account.
	/// </summary>
	/// <returns>A task that completes when the phone is signed out.</returns>
	public Task SignOutAsync() => SignOutAsync(CancellationToken.None);

	/// <summary>Signs this device out with caller cancellation.</summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the action finishes.</returns>
	public Task SignOutAsync(CancellationToken cancellationToken)
	{
		return RunAsync(async token =>
		{
			var result = await client.SignOutAsync(token).ConfigureAwait(false);
			if (result.IsFailure)
			{
				Error = result.Error.Message;
				return;
			}

			ShowSignedOut();

			// The sign-out is done, so forgetting the data does not stop on the token.
			await reset.ForgetAccountAsync(CancellationToken.None).ConfigureAwait(false);
		}, cancellationToken);
	}

	/// <summary>
	/// Asks the user to confirm the deletion of the account.
	/// </summary>
	public void RequestDelete()
	{
		if (!IsSignedIn || isActionRunning)
		{
			return;
		}

		IsConfirmingDelete = true;
		NotifyChanged();
	}

	/// <summary>
	/// Withdraws the request to delete the account.
	/// </summary>
	public void CancelDelete()
	{
		IsConfirmingDelete = false;
		NotifyChanged();
	}

	/// <summary>
	/// Deletes the account on the API; a deleted account shows a toast and the signed-out state, a refused deletion is shown in words and keeps the session.
	/// </summary>
	/// <returns>A task that completes when the account was deleted or the reason it was not was shown.</returns>
	public Task ConfirmDeleteAsync() => ConfirmDeleteAsync(CancellationToken.None);

	/// <summary>Deletes the account after confirmation with caller cancellation.</summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the action finishes.</returns>
	public Task ConfirmDeleteAsync(CancellationToken cancellationToken)
	{
		if (!IsConfirmingDelete)
		{
			return Task.CompletedTask;
		}

		return RunAsync(async token =>
		{
			IsConfirmingDelete = false;
			var result = await client.DeleteAccountAsync(token).ConfigureAwait(false);
			if (result.IsFailure)
			{
				ShowFailure(result.Error);
				return;
			}

			ShowSignedOut();
			toast.Show(DeletedText);

			// The server confirmed the deletion, so forgetting the data does not stop on the token.
			await reset.ForgetAccountAsync(CancellationToken.None).ConfigureAwait(false);
		}, cancellationToken);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		gate.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs an action while the sheet is busy and draws the result, whatever the outcome.
	/// </summary>
	/// <param name="action">The action.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the action ended and the sheet was drawn.</returns>
	private async Task RunAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken)
	{
		if (isActionRunning)
		{
			return;
		}

		isActionRunning = true;
		Error = string.Empty;
		NotifyChanged();
		var holdsGate = false;
		try
		{
			// A refresh that is running finishes first, so that it cannot overwrite what this action sets. The wait is short and does not
			// take the token, so that the session client still sees it and reports the cancellation.
			await gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
			holdsGate = true;
			await action(cancellationToken).ConfigureAwait(false);
		}
		catch (IOException)
		{
			Error = AccountTexts.SecureStorageFailed;
		}
		finally
		{
			if (holdsGate)
			{
				_ = gate.Release();
			}

			isActionRunning = false;
			NotifyChanged();
		}
	}

	/// <summary>
	/// Reads the account; a session the API ended shows the signed-out state with a reason, any other failure is shown and the session is kept.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the account was read or the reason it was not was recorded.</returns>
	private async Task LoadAccountAsync(CancellationToken cancellationToken)
	{
		var me = await client.GetMeAsync(cancellationToken).ConfigureAwait(false);
		if (me.IsSuccess)
		{
			Account = me.Value;
			return;
		}

		ShowFailure(me.Error);
	}

	/// <summary>
	/// Reads the account without showing a failure; a session the API ended shows as signed out, any other failure leaves the account unknown.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the account was read or the attempt was dropped.</returns>
	private async Task LoadAccountQuietlyAsync(CancellationToken cancellationToken)
	{
		var me = await client.GetMeAsync(cancellationToken).ConfigureAwait(false);
		if (me.IsSuccess)
		{
			Account = me.Value;
		}
		else if (string.Equals(me.Error.Code, AccountErrors.NotSignedInCode, StringComparison.Ordinal))
		{
			ShowSignedOut();
		}
	}

	/// <summary>
	/// Runs wherever the state of the account becomes known: a signed-in account settles the language, in the background so that the check
	/// is neither slowed nor broken by it. A fresh sign-in settles it once the sign-in is complete (<see cref="SignInAndReadAccountAsync"/>).
	/// </summary>
	/// <param name="freshSignIn">Whether the account signed in a moment ago, as opposed to being read again.</param>
	private void CheckAccount(bool freshSignIn)
	{
		if (IsSignedIn && !freshSignIn)
		{
			language.RequestSync();
		}
	}

	/// <summary>
	/// Signs in, reads the account, makes the screens read the data of the new account and settles the language; the one place where both
	/// the account sheet and the sign-in screen do it.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task with the sign-in failure, or a success.</returns>
	private async Task<Result> SignInAndReadAccountAsync(CancellationToken cancellationToken)
	{
		var result = await client.SignInAsync(cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			return result;
		}

		IsSignedIn = true;
		await LoadAccountAsync(cancellationToken).ConfigureAwait(false);
		CheckAccount(freshSignIn: true);
		await reset.ReloadAsync().ConfigureAwait(false);
		await language.SyncAsync(cancellationToken).ConfigureAwait(false);
		return Result.Success();
	}

	/// <summary>
	/// Records a failure of a call as the signed-in user.
	/// </summary>
	/// <param name="error">The failure.</param>
	private void ShowFailure(Pivot.Framework.Domain.Shared.Error error)
	{
		if (string.Equals(error.Code, AccountErrors.NotSignedInCode, StringComparison.Ordinal))
		{
			ShowSignedOut();
			Error = SessionEndedText;
			return;
		}

		Error = error.Message;
	}

	/// <summary>
	/// Puts the sheet in the signed-out state.
	/// </summary>
	private void ShowSignedOut()
	{
		IsSignedIn = false;
		IsConfirmingDelete = false;
		Account = null;
	}

	/// <summary>
	/// Formats a day for the sheet.
	/// </summary>
	/// <param name="day">The day.</param>
	/// <returns>The day as "17 Nov 2026", with the month name in the language of the screen.</returns>
	private static string Format(DateOnly day)
	{
		var screenCulture = CultureInfo.CurrentUICulture;
		return day.ToString("d MMM yyyy", screenCulture); // not-user-text: a date format string, not a text
	}
	#endregion
}
