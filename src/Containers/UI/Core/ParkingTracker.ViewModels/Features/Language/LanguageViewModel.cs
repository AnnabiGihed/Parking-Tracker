using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The language of the app (ADR-0044, sections 3 and 4): the language in use, the rules that keep the phone and the account in
///              step, and the small sheet of the Account tab where the user changes it. Before a sign-in the language is the kept one,
///              else the first the phone offers. At a sign-in, at start and on return (<see cref="SyncAsync"/>) the server wins: an
///              account without a language receives the one of the phone and a different language of the account replaces the phone's.
///              A change in the sheet is written to the server first; only when the server stored it is it kept on the phone and applied,
///              so that offline or after a failure the language stays as it was and the sheet says why. Applying a language asks the host
///              (<see cref="ILanguageApplier"/>) and then raises <see cref="LanguageApplied"/>, which the shell answers by loading the
///              page again, because the texts of the screens are read once when they are drawn. It drives the sheet through
///              <see cref="IDialogViewModel"/>, so this class never references Radzen.
/// </summary>
public sealed partial class LanguageViewModel : ViewModelBase, IDialogViewModel, ILanguageSync, IDisposable
{
	#region Static Instances
	/// <summary>
	/// The choices the sheet offers, in the order it shows them.
	/// </summary>
	public static readonly IReadOnlyList<AppLanguage> Choices = AppLanguage.All;
	#endregion

	#region Fields
	/// <summary>
	/// The copy of the language the phone keeps.
	/// </summary>
	private readonly ILanguageStore store;

	/// <summary>
	/// The preferences endpoint of the account.
	/// </summary>
	private readonly IPreferencesClient client;

	/// <summary>
	/// What the phone does when the language changes.
	/// </summary>
	private readonly ILanguageApplier applier;

	/// <summary>
	/// The languages of the phone, for the default before a choice.
	/// </summary>
	private readonly IPhoneLocales locales;

	/// <summary>
	/// The connection status, which decides whether the language can be changed.
	/// </summary>
	private readonly INetworkStatus network;

	/// <summary>
	/// Whether the signed-in account is verified as the phone's owner, which the sync waits for.
	/// </summary>
	private readonly OwnerVerification verification;

	/// <summary>
	/// Records a failure of a sync that nobody waits for.
	/// </summary>
	private readonly ILogger<LanguageViewModel> logger;

	/// <summary>
	/// Lets one read or change run at a time, so that a change in the sheet and a sync cannot cross.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the language in use; the phone's default until <see cref="LoadAsync"/> read the kept one.
	/// </summary>
	public AppLanguage Current { get; private set; } = AppLanguage.Default;

	/// <inheritdoc />
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets a value indicating whether a change is being saved on the server.
	/// </summary>
	public bool IsBusy { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the sheet lets the user choose: it needs a connection, because the server stores the language first.
	/// </summary>
	public bool CanChange => network.IsOnline && !IsBusy;

	/// <summary>
	/// Gets the reason the last change was refused, or <see langword="null"/> when there is none to show.
	/// </summary>
	public string? Error { get; private set; }

	/// <summary>
	/// Gets the reason the choices are disabled while the phone is offline, for the sheet.
	/// </summary>
	public static string OfflineReason => LanguageTexts.OfflineReason;

	/// <summary>
	/// Gets the name of the language in use, for the row of the Account tab.
	/// </summary>
	public string CurrentName => NameOf(Current);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="LanguageViewModel"/> class.
	/// </summary>
	/// <param name="store">The copy of the language the phone keeps.</param>
	/// <param name="client">The preferences endpoint of the account.</param>
	/// <param name="applier">What the phone does when the language changes.</param>
	/// <param name="locales">The languages of the phone.</param>
	/// <param name="network">The connection status.</param>
	/// <param name="verification">Whether the signed-in account is verified as the phone's owner.</param>
	/// <param name="logger">Records a failure of a sync that nobody waits for.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public LanguageViewModel(ILanguageStore store, IPreferencesClient client, ILanguageApplier applier, IPhoneLocales locales, INetworkStatus network, OwnerVerification verification, ILogger<LanguageViewModel> logger)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(applier);
		ArgumentNullException.ThrowIfNull(locales);
		ArgumentNullException.ThrowIfNull(network);
		ArgumentNullException.ThrowIfNull(verification);
		ArgumentNullException.ThrowIfNull(logger);
		this.store = store;
		this.client = client;
		this.applier = applier;
		this.locales = locales;
		this.network = network;
		this.verification = verification;
		this.logger = logger;
	}
	#endregion

	#region Events
	/// <summary>
	/// Occurs after a language was kept and applied by the phone, so that the shell loads the page again in it. It is not raised when
	/// the language is only read at start.
	/// </summary>
	public event EventHandler? LanguageApplied;
	#endregion

	#region Public Methods
	/// <summary>
	/// Gives the name of a language, written in that language.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <returns>"English", "Français" or "Nederlands".</returns>
	public static string NameOf(AppLanguage language)
	{
		ArgumentNullException.ThrowIfNull(language);
		if (language == AppLanguage.French)
		{
			return LanguageTexts.NameFrench;
		}

		return language == AppLanguage.Dutch ? LanguageTexts.NameDutch : LanguageTexts.NameEnglish;
	}

	/// <summary>
	/// Opens the sheet where the language is chosen, without an old reason.
	/// </summary>
	public void Open()
	{
		Error = null;
		IsOpen = true;
		NotifyChanged();
	}

	/// <inheritdoc />
	public void Close()
	{
		IsOpen = false;
		NotifyChanged();
	}

	/// <summary>
	/// Reads the language in use: the kept one, else the first the phone offers. Nothing is kept here, so a phone that changes its language
	/// before the first sign-in is followed.
	/// </summary>
	/// <returns>A task that completes when the language was read.</returns>
	public async Task LoadAsync()
	{
		Current = await store.ReadAsync().ConfigureAwait(false) ?? PhoneLanguage.Default(locales);
		NotifyChanged();
	}

	/// <summary>
	/// Changes the language: the server stores it first, and only then the phone keeps and applies it. Offline, or when the server
	/// does not store it, nothing changes and <see cref="Error"/> says why.
	/// </summary>
	/// <param name="language">The language the user chose.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the language was changed, or the reason it was not was recorded.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="language"/> is <see langword="null"/>.</exception>
	public async Task ChooseAsync(AppLanguage language, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(language);
		if (language == Current)
		{
			Close();
			return;
		}

		if (!network.IsOnline)
		{
			Refuse(LanguageTexts.OfflineReason);
			return;
		}

		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		bool applied;
		try
		{
			applied = await SaveOnServerThenApplyAsync(language, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			gate.Release();
		}

		// After the gate: the shell answers by reloading the page, which disposes this view model and its gate.
		if (applied)
		{
			LanguageApplied?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <summary>
	/// Keeps and applies a language without asking the server, for a language that came from the server and for the emulator test.
	/// </summary>
	/// <param name="language">The language to use.</param>
	/// <returns>A task that completes when the language is kept and applied and the shell was told.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="language"/> is <see langword="null"/>.</exception>
	public async Task ApplyLocallyAsync(AppLanguage language)
	{
		ArgumentNullException.ThrowIfNull(language);
		await KeepAndApplyAsync(language).ConfigureAwait(false);
		LanguageApplied?.Invoke(this, EventArgs.Empty);
	}
	#endregion

	#region ILanguageSync Implementation
	/// <inheritdoc />
	public async Task SyncAsync(CancellationToken cancellationToken = default)
	{
		if (!network.IsOnline || !verification.IsVerified || !await gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
		{
			return;
		}

		var applied = false;
		try
		{
			var preferences = await client.GetAsync(cancellationToken).ConfigureAwait(false);
			if (preferences.IsSuccess)
			{
				applied = await SettleAsync(preferences.Value.Language, cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			gate.Release();
		}

		// After the gate: the shell answers by reloading the page, which disposes this view model and its gate.
		if (applied)
		{
			LanguageApplied?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <inheritdoc />
	public void RequestSync() => _ = SyncInBackgroundAsync();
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
	/// Runs <see cref="SyncAsync"/> for a caller that does not wait for it.
	/// </summary>
	/// <returns>A task that completes when the sync ended, whatever its outcome.</returns>
	private async Task SyncInBackgroundAsync()
	{
		try
		{
			await SyncAsync(CancellationToken.None).ConfigureAwait(false);
		}
		catch (ObjectDisposedException)
		{
			// The page was loaded again during the call and this view model went with it; the new page settles the language itself.
		}
		catch (Exception problem)
		{
			// Background boundary: nobody awaits this task, and the next start, return to the front or return of the network settles the
			// language again, so the failure is recorded and the caller goes on.
			LogBackgroundSyncFailed(logger, problem);
		}
	}

	/// <summary>
	/// Writes a language to the server and, when it was stored, keeps and applies it.
	/// </summary>
	/// <param name="language">The language the user chose.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task with <see langword="true"/> when the language was kept and applied, so the caller announces it once the gate is free;
	/// <see langword="false"/> when the refusal was recorded.</returns>
	private async Task<bool> SaveOnServerThenApplyAsync(AppLanguage language, CancellationToken cancellationToken)
	{
		IsBusy = true;
		Error = null;
		NotifyChanged();
		try
		{
			var saved = await client.SaveAsync(new PreferencesDocument(language.Code), cancellationToken).ConfigureAwait(false);
			if (saved.IsFailure)
			{
				Refuse(ReasonOf(saved.Error.Code));
				return false;
			}

			IsOpen = false;
			await KeepAndApplyAsync(language).ConfigureAwait(false);
			return true;
		}
		finally
		{
			IsBusy = false;
			NotifyChanged();
		}
	}

	/// <summary>
	/// Settles the language of the phone against the one the account holds.
	/// </summary>
	/// <param name="serverCode">The code the server holds, or <see langword="null"/> when the account never chose a language.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task with <see langword="true"/> when the language of the phone was replaced, so the caller announces it once the gate is
	/// free; <see langword="false"/> otherwise.</returns>
	private async Task<bool> SettleAsync(string? serverCode, CancellationToken cancellationToken)
	{
		if (serverCode is null)
		{
			var created = await client.SaveAsync(new PreferencesDocument(Current.Code), cancellationToken).ConfigureAwait(false);
			if (created.IsSuccess)
			{
				await store.SaveAsync(Current).ConfigureAwait(false);
			}

			return false;
		}

		var parsed = AppLanguage.Parse(serverCode);
		if (parsed.IsFailure)
		{
			return false;
		}

		if (parsed.Value != Current)
		{
			await KeepAndApplyAsync(parsed.Value).ConfigureAwait(false);
			return true;
		}

		if (await store.ReadAsync().ConfigureAwait(false) != Current)
		{
			await store.SaveAsync(Current).ConfigureAwait(false);
		}

		return false;
	}

	/// <summary>
	/// Keeps a language on the phone and applies it, without announcing it.
	/// </summary>
	/// <param name="language">The language to use.</param>
	/// <returns>A task that completes when the language is kept and applied.</returns>
	private async Task KeepAndApplyAsync(AppLanguage language)
	{
		await store.SaveAsync(language).ConfigureAwait(false);
		Current = language;
		await applier.ApplyAsync(language).ConfigureAwait(false);
		NotifyChanged();
	}

	/// <summary>
	/// Records why a change was refused and shows it.
	/// </summary>
	/// <param name="reason">The text for the user.</param>
	private void Refuse(string reason)
	{
		Error = reason;
		NotifyChanged();
	}

	/// <summary>
	/// Gives the text for the failure of the write: no connection is its own reason, anything else is a failed save.
	/// </summary>
	/// <param name="code">The code of the error.</param>
	/// <returns>The text for the user.</returns>
	private static string ReasonOf(string code)
	{
		return string.Equals(code, AccountErrors.NetworkCode, StringComparison.Ordinal) ? LanguageTexts.OfflineReason : LanguageTexts.SaveFailed;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Records that a sync nobody waits for failed.
	/// </summary>
	/// <param name="logger">The logger of the view model.</param>
	/// <param name="problem">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Settling the language with the account failed; the next start or return to the front tries again")]
	private static partial void LogBackgroundSyncFailed(ILogger logger, Exception problem);
	#endregion
}
