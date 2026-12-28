using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Navigation;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The \"Shared car\" section of the Account tab (ADR-0058): offering a code, joining with one and stopping. A code is\n///              held only while it can be used on this screen: never stored, logged or put in an address.
/// </summary>
public sealed class CarShareViewModel : ViewModelBase, IDialogViewModel, IDisposable
{
	#region Fields
	/// <summary>
	/// The side of the shared car.
	/// </summary>
	private readonly ICarShareStore store;

	/// <summary>
	/// The server.
	/// </summary>
	private readonly ICarShareClient client;

	/// <summary>
	/// The parked car.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Writes what still waits before the car of the account changes.
	/// </summary>
	private readonly IPendingWriteFlusher flusher;

	/// <summary>
	/// The reminder alarms.
	/// </summary>
	private readonly IAlarmScheduler alarms;

	/// <summary>
	/// Plans the alerts before the paid hours.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner;

	/// <summary>
	/// The home screen widget.
	/// </summary>
	private readonly ICarWidgetUpdater widget;

	/// <summary>
	/// The Car tab.
	/// </summary>
	private readonly CarViewModel car;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Tells when the data of the account is dropped.
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// The code on screen, or <see langword="null"/>.
	/// </summary>
	private CarShareCode? code;

	/// <summary>
	/// Removes the code when it stops working.
	/// </summary>
	private ITimer? expiry;

	/// <summary>
	/// Counts the accounts, so that a late answer for a former one is ignored.
	/// </summary>
	private int account;

	/// <summary>
	/// Counts the times the screen was left, so that a late answer opens no sheet and shows no code or message there.
	/// </summary>
	private int screen;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareViewModel"/> class.
	/// </summary>
	/// <param name="store">The side of the shared car.</param>
	/// <param name="client">The server.</param>
	/// <param name="settings">The parked car.</param>
	/// <param name="flusher">Writes what still waits.</param>
	/// <param name="alarms">The reminder alarms.</param>
	/// <param name="planner">Plans the alerts before the paid hours.</param>
	/// <param name="widget">The home screen widget.</param>
	/// <param name="car">The Car tab.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="resetNotice">Tells when the data of the account is dropped.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarShareViewModel(ICarShareStore store, ICarShareClient client, ISettingsStore settings, IPendingWriteFlusher flusher, IAlarmScheduler alarms, IMoveCarAlertPlanner planner, ICarWidgetUpdater widget, CarViewModel car, TimeProvider clock, AccountDataResetNotice resetNotice)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(flusher);
		ArgumentNullException.ThrowIfNull(alarms);
		ArgumentNullException.ThrowIfNull(planner);
		ArgumentNullException.ThrowIfNull(widget);
		ArgumentNullException.ThrowIfNull(car);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(resetNotice);
		this.store = store;
		this.client = client;
		this.settings = settings;
		this.flusher = flusher;
		this.alarms = alarms;
		this.planner = planner;
		this.widget = widget;
		this.car = car;
		this.clock = clock;
		this.resetNotice = resetNotice;
		store.Changed += OnStoreChanged;
		resetNotice.DataReset += OnReset;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the section is shown.
	/// </summary>
	public bool IsVisible => store.IsSharingPossible;

	/// <summary>
	/// Gets the side of the account, or <see langword="null"/> while it is not known.
	/// </summary>
	public CarShareRole? Role => store.Current?.Role;

	/// <summary>
	/// Gets the sheet that is open.
	/// </summary>
	public CarShareStep Step { get; private set; }

	/// <inheritdoc />
	public bool IsOpen => Step != CarShareStep.None;

	/// <summary>
	/// Gets a value indicating whether a request runs; the buttons are locked then.
	/// </summary>
	public bool IsBusy { get; private set; }

	/// <summary>
	/// Gets the message of the last failure, or an empty text.
	/// </summary>
	public string ErrorText { get; private set; } = string.Empty;

	/// <summary>
	/// Gets the code typed in the sheet.
	/// </summary>
	public string CodeInput { get; private set; } = string.Empty;

	/// <summary>
	/// Gets the code to show, or <see langword="null"/>.
	/// </summary>
	public string? Code => code is { } shown && clock.GetUtcNow() < shown.ExpiresAt ? shown.Code : null;

	/// <summary>
	/// Gets the line that says until when the code works.
	/// </summary>
	public string CodeExpiresText => code is null ? string.Empty : ResourceText.Format(CarShareTexts.CodeExpires, ClockText.ShortTime(TimeZoneInfo.ConvertTime(code.ExpiresAt, clock.LocalTimeZone)));
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the side of the account, for the section that is shown.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when read.</returns>
	public async Task LoadAsync(CancellationToken cancellationToken = default)
	{
		var started = account;
		var shownOn = screen;
		var read = await store.RefreshAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
		if (started != account)
		{
			return;
		}

		ShowError(shownOn, read.IsSuccess ? string.Empty : TextOf(read.Error));
		NotifyChanged();
	}

	/// <summary>
	/// Asks for a code and shows it.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when answered.</returns>
	public Task ShareAsync(CancellationToken cancellationToken = default)
	{
		var shownOn = screen;
		return RunAsync(async started =>
		{
			var made = await client.CreateCodeAsync(cancellationToken).ConfigureAwait(false);
			if (started != account)
			{
				return;
			}

			if (made.IsFailure)
			{
				ShowError(shownOn, TextOf(made.Error));
				_ = await store.RefreshAsync(force: true, cancellationToken).ConfigureAwait(false);
				return;
			}

			if (shownOn == screen)
			{
				Show(made.Value);
			}
		});
	}

	/// <summary>
	/// Opens the sheet to type a code.
	/// </summary>
	public void OpenJoin() => Go(CarShareStep.EnterCode, string.Empty);

	/// <summary>
	/// Takes the typed code and shows what joining means.
	/// </summary>
	/// <param name="typed">The typed code.</param>
	public void SubmitCode(string? typed)
	{
		if (IsBusy || Step != CarShareStep.EnterCode || string.IsNullOrWhiteSpace(typed))
		{
			return;
		}

		Go(CarShareStep.ConfirmJoin, typed.Trim());
	}

	/// <summary>
	/// Joins with the typed code; with a car still saved, asks to clear it first.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when answered.</returns>
	public Task ConfirmJoinAsync(CancellationToken cancellationToken = default)
	{
		if (Step != CarShareStep.ConfirmJoin)
		{
			return Task.CompletedTask;
		}

		var shownOn = screen;
		return RunAsync(async started =>
		{
			// A write that waits belongs to the own car, and would be dropped by joining.
			if (!await flusher.FlushAsync(cancellationToken).ConfigureAwait(false))
			{
				ShowError(shownOn, CarShareTexts.NoConnection);
				return;
			}

			var joined = await client.JoinAsync(CodeInput, cancellationToken).ConfigureAwait(false);
			if (started != account)
			{
				return;
			}

			if (joined.IsSuccess)
			{
				Joined(joined.Value);
			}
			else if (Step == CarShareStep.ConfirmJoin && string.Equals(joined.Error.Code, CarShareFailures.CarStillSaved, StringComparison.Ordinal))
			{
				// Only while the sheet is still there: a screen that was left has dropped the code.
				Step = CarShareStep.ConfirmClearCar;
			}
			else
			{
				ShowError(shownOn, TextOf(joined.Error));
			}
		});
	}

	/// <summary>
	/// Clears the own car and joins again.
	/// </summary>
	/// <param name="cancellationToken">Cancels the requests.</param>
	/// <returns>A task that completes when answered.</returns>
	public Task ClearCarAndJoinAsync(CancellationToken cancellationToken = default)
	{
		if (Step != CarShareStep.ConfirmClearCar)
		{
			return Task.CompletedTask;
		}

		var typed = CodeInput;
		var shownOn = screen;
		return RunAsync(async started =>
		{
			var cleared = await ClearOwnCarAsync(shownOn, cancellationToken).ConfigureAwait(false);
			if (started != account || cleared is null)
			{
				return;
			}

			var joined = await client.JoinAsync(typed, cancellationToken).ConfigureAwait(false);
			if (started != account)
			{
				return;
			}

			if (joined.IsSuccess)
			{
				Joined(joined.Value);
				return;
			}

			Step = CarShareStep.None;
			CodeInput = string.Empty;
			ShowError(shownOn, cleared.Value ? ResourceText.Format(CarShareTexts.ClearedNotJoined, TextOf(joined.Error)) : TextOf(joined.Error));
		});
	}

	/// <summary>
	/// Shows what stopping means.
	/// </summary>
	public void AskStop()
	{
		if (!IsBusy && store.IsShared)
		{
			Go(CarShareStep.ConfirmStop, string.Empty);
		}
	}

	/// <summary>
	/// Stops sharing.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when answered.</returns>
	public Task ConfirmStopAsync(CancellationToken cancellationToken = default)
	{
		if (Step != CarShareStep.ConfirmStop)
		{
			return Task.CompletedTask;
		}

		var shownOn = screen;
		return RunAsync(async started =>
		{
			var stopped = await client.StopAsync(cancellationToken).ConfigureAwait(false);
			if (started != account)
			{
				return;
			}

			if (stopped.IsFailure)
			{
				ShowError(shownOn, TextOf(stopped.Error));
				return;
			}

			Step = CarShareStep.None;
			store.Apply(new CarShareStatus(CarShareRole.None, null, null));
		});
	}

	/// <inheritdoc />
	public void Close()
	{
		if (!IsOpen)
		{
			return;
		}

		Go(CarShareStep.None, string.Empty);
	}

	/// <summary>
	/// Drops what only this screen may hold: the sheet, the typed code and the code on screen.
	/// </summary>
	public void LeaveScreen()
	{
		Drop();
		NotifyChanged();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		store.Changed -= OnStoreChanged;
		resetNotice.DataReset -= OnReset;
		expiry?.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Says why something failed.
	/// </summary>
	/// <param name="error">The failure.</param>
	/// <returns>The message.</returns>
	private static string TextOf(Error error)
	{
		return error.Code switch
		{
			AccountErrors.NetworkCode => CarShareTexts.NoConnection,
			AccountErrors.NotSignedInCode or AccountErrors.SessionChangedCode => CarShareTexts.SignInAgain,
			CarShareFailures.CodeInvalid => CarShareTexts.CodeInvalid,
			CarShareFailures.OwnCode => CarShareTexts.OwnCode,
			CarShareFailures.AlreadyShared => CarShareTexts.AlreadyShared,
			CarShareFailures.MemberCannotShare => CarShareTexts.MemberCannotShare,
			CarShareFailures.AlreadyMember => CarShareTexts.AlreadyMember,
			CarShareFailures.OwnerCannotJoin => CarShareTexts.OwnerCannotJoin,
			CarShareFailures.SwitchedOff => CarShareTexts.SwitchedOff,
			CarShareFailures.TooManyRequests => CarShareTexts.TooManyRequests,
			CarShareFailures.Unavailable => CarShareTexts.Unavailable,
			_ => CarShareTexts.Failed,
		};
	}

	/// <summary>
	/// Clears the own parked car before joining.
	/// </summary>
	/// <param name="shownOn">The screen the join started on.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task with whether a car was removed, or <see langword="null"/> when joining must not go on.</returns>
	private async Task<bool?> ClearOwnCarAsync(int shownOn, CancellationToken cancellationToken)
	{
		ParkedCar? own;
		try
		{
			own = await settings.GetCarAsync().ConfigureAwait(false);
		}
		catch (SavedDataUnreadableException)
		{
			ShowError(shownOn, CarShareTexts.ClearPending);
			return null;
		}

		if (own is null)
		{
			return false;
		}

		var outcome = await settings.LeaveCarAsync(own).ConfigureAwait(false);
		if (outcome is CarLeaveOutcome.Pending or CarLeaveOutcome.NewerCar)
		{
			ShowError(shownOn, outcome == CarLeaveOutcome.Pending ? CarShareTexts.ClearPending : CarShareTexts.ClearNewer);
			return null;
		}

		await alarms.CancelAsync(ReminderGroup.Timer, cancellationToken).ConfigureAwait(false);
		await planner.CancelAsync(cancellationToken).ConfigureAwait(false);
		await car.LoadAsync().ConfigureAwait(false);
		_ = widget.RefreshAsync(CancellationToken.None);
		return outcome == CarLeaveOutcome.Removed;
	}

	/// <summary>
	/// Takes over a successful join.
	/// </summary>
	/// <param name="status">The new status.</param>
	private void Joined(CarShareStatus status)
	{
		Step = CarShareStep.None;
		CodeInput = string.Empty;
		store.Apply(status);
	}

	/// <summary>
	/// Shows a message, unless the screen it belongs to was left.
	/// </summary>
	/// <param name="shownOn">The screen the action started on.</param>
	/// <param name="message">The message.</param>
	private void ShowError(int shownOn, string message)
	{
		if (shownOn == screen)
		{
			ErrorText = message;
		}
	}

	/// <summary>
	/// Runs one action with the buttons locked.
	/// </summary>
	/// <param name="action">The action, given the account it started for.</param>
	/// <returns>A task that completes when done.</returns>
	private async Task RunAsync(Func<int, Task> action)
	{
		if (IsBusy)
		{
			return;
		}

		var started = account;
		IsBusy = true;
		ErrorText = string.Empty;
		NotifyChanged();
		try
		{
			await action(started).ConfigureAwait(false);
		}
		finally
		{
			IsBusy = false;
			NotifyChanged();
		}
	}

	/// <summary>
	/// Opens or closes a sheet.
	/// </summary>
	/// <param name="step">The sheet.</param>
	/// <param name="typed">The typed code to keep.</param>
	private void Go(CarShareStep step, string typed)
	{
		Step = step;
		CodeInput = typed;
		ErrorText = string.Empty;
		NotifyChanged();
	}

	/// <summary>
	/// Shows a code until it stops working.
	/// </summary>
	/// <param name="made">The code.</param>
	private void Show(CarShareCode made)
	{
		expiry?.Dispose();
		code = made;
		var left = made.ExpiresAt - clock.GetUtcNow();
		expiry = clock.CreateTimer(_ => Expire(), null, left > TimeSpan.Zero ? left : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
	}

	/// <summary>
	/// Removes a code that stopped working.
	/// </summary>
	private void Expire()
	{
		DropCode();
		ErrorText = CarShareTexts.CodeExpired;
		NotifyChanged();
	}

	/// <summary>
	/// Forgets the code on screen.
	/// </summary>
	private void DropCode()
	{
		code = null;
		expiry?.Dispose();
		expiry = null;
	}

	/// <summary>
	/// Forgets the sheet, the typed code, the code on screen and the message.
	/// </summary>
	private void Drop()
	{
		screen++;
		DropCode();
		Step = CarShareStep.None;
		CodeInput = string.Empty;
		ErrorText = string.Empty;
	}

	/// <summary>
	/// Follows the side of the account: once somebody joined, the code is used up.
	/// </summary>
	/// <param name="sender">The sender.</param>
	/// <param name="e">No data.</param>
	private void OnStoreChanged(object? sender, EventArgs e)
	{
		if (store.IsShared)
		{
			DropCode();
		}

		NotifyChanged();
	}

	/// <summary>
	/// Forgets everything of the account that left.
	/// </summary>
	/// <param name="sender">The sender.</param>
	/// <param name="e">No data.</param>
	private void OnReset(object? sender, EventArgs e)
	{
		account++;
		Drop();
		NotifyChanged();
	}
	#endregion
}
