using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parked car and its timer on the server (ADR-0043), with the copy in memory and the one pending write. A change is made in
///              memory at once, so that the alarm and the screen follow without waiting, and is written to the server; when the write cannot be
///              made (no network, a server error) it stays as the single pending write and is retried by <see cref="FlushAsync"/> and by every read
///              and change that follows. While a write is pending the memory copy is the truth and is never overwritten by a read. A <c>412</c>
///              reads the server again: the session with the newer <c>parkedAt</c> wins; with the same or an older one the write is repeated on the
///              new revision. Some writes are narrower: a change of the timer, or an edit of a car the server holds, never brings back a car the
///              server no longer holds, and leaving a car never removes one parked later. A refusal that a retry does not fix drops the write, forgets the copy and logs the status only. The decision of the
///              session is not sent: the phone keeps the sentence it showed in memory only. A car, a timer or a leave that
///              was started while the side of a shared car had never been read (ADR-0058) is sent only when this phone turns out not to be the
///              second person's.
/// </summary>
internal sealed partial class SessionResource : IDisposable
{
	#region Constants
	/// <summary>
	/// How many times a write is repeated on a fresh revision after a <c>412</c> before it stays pending.
	/// </summary>
	public const int MaximumConflictRetries = 2;

	/// <summary>
	/// The largest accuracy, in metres, that the server accepts; a larger or negative one is left out, because the refusal would cost the driver the car.
	/// </summary>
	private const double MaximumAccuracyMetres = 10000;
	#endregion

	#region Fields
	/// <summary>
	/// The port of the session.
	/// </summary>
	private readonly IParkingSessionClient client;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The side of the shared car, or <see langword="null"/> where nothing is shared.
	/// </summary>
	private readonly ICarShareStore? shares;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<SessionResource> logger;

	/// <summary>
	/// The copy in memory.
	/// </summary>
	private readonly ResourceSlot<SessionState> slot = new();

	/// <summary>
	/// Lets one change or flush at a time run.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// The write that is owed, guarded by <see cref="gate"/>.
	/// </summary>
	private volatile PendingWrite pending;

	/// <summary>
	/// What the owed write changes, which decides what it may do when the server changed. Guarded by <see cref="gate"/>.
	/// </summary>
	private WriteKind owedKind;

	/// <summary>
	/// When the car that the owed delete leaves was parked. Guarded by <see cref="gate"/>.
	/// </summary>
	private DateTimeOffset leftParkedAt;

	/// <summary>
	/// Whether the server may have held the car of the owed delete, so that finding none means somebody else removed it. Guarded by <see cref="gate"/>.
	/// </summary>
	private bool serverHeldCar;

	/// <summary>
	/// How the latest delete ended. Guarded by <see cref="gate"/>.
	/// </summary>
	private CarLeaveOutcome deleteOutcome;

	/// <summary>
	/// Whether a write is on its way to the server.
	/// </summary>
	private volatile bool sending;

	/// <summary>
	/// Whether the car of the account changed while a write was on its way; its answer says whether it was lost.
	/// </summary>
	private volatile bool swappedWhileSending;

	/// <summary>
	/// Counts the changes that were lost because the car of the account changed.
	/// </summary>
	private int dropped;

	/// <summary>
	/// Counts the times the account got another car, so that a change that waited for its turn is not made on the other one.
	/// </summary>
	private int swaps;

	/// <summary>
	/// How often the car was given up for another car or account. A write that the server refused for good does not count.
	/// </summary>
	private int replacements;

	/// <summary>
	/// Whether the pending write was left waiting while the side of this phone in a shared car had never been read.
	/// </summary>
	private bool madeWithoutSide;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SessionResource"/> class.
	/// </summary>
	/// <param name="client">The port of the session.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <param name="shares">The side of the shared car, or <see langword="null"/> where nothing is shared.</param>
	/// <exception cref="ArgumentNullException"><paramref name="client"/>, <paramref name="clock"/> or <paramref name="logger"/> is <see langword="null"/>.</exception>
	public SessionResource(IParkingSessionClient client, TimeProvider clock, ILogger<SessionResource> logger, ICarShareStore? shares = null)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.client = client;
		this.clock = clock;
		this.logger = logger;
		this.shares = shares;
		if (shares is not null)
		{
			shares.RoleChanging += OnCarSwapping;
		}
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the write that is owed to the server.
	/// </summary>
	public PendingWrite Pending => pending;
	#endregion

	#region Logging
	/// <summary>
	/// Logs a write that the server refused for good.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="status">The HTTP status.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "The server refused the parking session ({Status}); the write is dropped")]
	private static partial void LogRefused(ILogger logger, int status);

	/// <summary>
	/// Logs a write that stays pending.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="code">The code of the failure.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "The parking session could not be written ({Code}); it stays pending")]
	private static partial void LogPending(ILogger logger, string code);

	/// <summary>
	/// Logs that the change of another phone won.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Another change of the parking session wins; it replaces the pending write")]
	private static partial void LogServerWon(ILogger logger);
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the car and the timer: the memory copy while a write is pending or the copy is fresh, otherwise the server.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the state, or the failure when nothing was ever loaded and the server cannot be reached.</returns>
	public async Task<Result<SessionState>> GetAsync(CancellationToken cancellationToken = default)
	{
		if (pending != PendingWrite.None)
		{
			_ = await FlushAsync(cancellationToken).ConfigureAwait(false);
		}

		// The load runs under the gate, so that a change made while the server answers is not overwritten by the older answer.
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (pending != PendingWrite.None)
			{
				return Result.Success(slot.Value ?? SessionState.Empty);
			}

			var loaded = await slot.LoadAsync(
				revision => client.GetAsync(revision, cancellationToken),
				document => new SessionState(ToCar(document), ToTimer(document.Timer)),
				clock.GetUtcNow()).ConfigureAwait(false);
			return loaded.IsFailure ? Result.Failure<SessionState>(loaded.Error) : Result.Success(slot.Value ?? SessionState.Empty);
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <summary>
	/// Reads when the car was parked, only when the server holds it and no write or delete is owed.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the moment, or <see langword="null"/>.</returns>
	public async Task<DateTimeOffset?> GetSavedCarTimeAsync(CancellationToken cancellationToken = default)
	{
		// A read that fails leaves no revision behind, so its result needs no look.
		_ = await GetAsync(cancellationToken).ConfigureAwait(false);
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			return pending == PendingWrite.None && slot.Revision is not null ? slot.Value?.Car?.Time : null;
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <summary>
	/// Saves the car; a running timer is kept when it ends after the car was parked.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with what became of the change, once it is in memory and the write was tried.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="car"/> is <see langword="null"/>.</exception>
	public Task<CarSaveOutcome> ChangeAsync(ParkedCar car, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(car);
		return ChangeAsync(state => new SessionState(car, state.Timer is { } timer && timer.End > car.Time ? timer : null), car, cancellationToken);
	}

	/// <summary>
	/// Starts or stops the timer; a timer without a car stays in memory.
	/// </summary>
	/// <param name="timer">The timer, or <see langword="null"/> to stop it.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with what became of the change, once it is in memory and the write was tried.</returns>
	public Task<CarSaveOutcome> ChangeAsync(ParkingTimer? timer, CancellationToken cancellationToken = default)
	{
		return ChangeAsync(state => state with { Timer = timer }, savedCar: null, cancellationToken);
	}

	/// <summary>
	/// Forgets the car and its timer in one step, unless a car parked later than <paramref name="expected"/> is held here or by the server.
	/// </summary>
	/// <param name="expected">The car the user left.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with what became of the car.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="expected"/> is <see langword="null"/>.</exception>
	public async Task<CarLeaveOutcome> LeaveAsync(ParkedCar expected, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(expected);

		// Another car or account from here on, also while this waits, makes the car that was to be left somebody else's: it is not removed.
		var replacementsBefore = Volatile.Read(ref replacements);
		var isSideUnread = shares is { Current: null };
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			_ = await FlushLockedAsync(cancellationToken).ConfigureAwait(false);

			// Asked for while the side was never read, and the phone is the second person's: it was not meant for the car of another.
			if (replacementsBefore != Volatile.Read(ref replacements) || (isSideUnread && IsSecondPerson()))
			{
				return CarLeaveOutcome.AlreadyGone;
			}

			var held = slot.Value?.Car;
			if (held?.IsParkedAfter(expected.Time) == true)
			{
				return CarLeaveOutcome.NewerCar;
			}

			if (held is null && slot.IsLoaded)
			{
				return pending == PendingWrite.Delete ? CarLeaveOutcome.Pending : CarLeaveOutcome.AlreadyGone;
			}

			leftParkedAt = expected.Time;
			madeWithoutSide = isSideUnread;
			serverHeldCar = !slot.IsLoaded || slot.Revision is not null;
			deleteOutcome = CarLeaveOutcome.Removed;
			slot.Set(slot.Revision, SessionState.Empty, clock.GetUtcNow());
			pending = PendingWrite.Delete;
			_ = await FlushLockedAsync(cancellationToken, immediate: true).ConfigureAwait(false);
			_ = await SettleSideAsync(cancellationToken).ConfigureAwait(false);
			if (replacementsBefore != Volatile.Read(ref replacements))
			{
				return CarLeaveOutcome.AlreadyGone;
			}

			return pending == PendingWrite.Delete ? CarLeaveOutcome.Pending : deleteOutcome;
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <summary>
	/// Writes the pending change, if any.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when nothing is pending afterwards.</returns>
	public async Task<bool> FlushAsync(CancellationToken cancellationToken = default)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			return await FlushLockedAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <summary>
	/// Forgets the copy in memory and any owed write, after the account's data was wiped or another account signed in.
	/// </summary>
	public void Forget()
	{
		_ = Interlocked.Increment(ref replacements);
		pending = PendingWrite.None;
		madeWithoutSide = false;
		slot.Forget();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		if (shares is not null)
		{
			shares.RoleChanging -= OnCarSwapping;
		}

		gate.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Drops what is held, and what still waits to be written, when the account gets another car: it belongs to the former one and is never
	/// written to the other. A car or timer that was lost so is reported; a leave that is dropped needs no word.
	/// </summary>
	/// <param name="sender">The side of the shared car.</param>
	/// <param name="e">Nothing.</param>
	private void OnCarSwapping(object? sender, EventArgs e)
	{
		_ = Interlocked.Increment(ref swaps);
		if (pending == PendingWrite.Write)
		{
			if (sending)
			{
				swappedWhileSending = true;
			}
			else
			{
				ReportDropped();
			}
		}

		Forget();
	}

	/// <summary>
	/// Counts a lost change and tells the screens.
	/// </summary>
	private void ReportDropped()
	{
		_ = Interlocked.Increment(ref dropped);
		shares?.ReportDroppedChange();
	}

	/// <summary>
	/// Changes the state in memory and, when it holds a car, marks the write that is owed and tries it once. Without a car a timer
	/// stays in memory only, and an owed delete stays owed.
	/// </summary>
	/// <param name="change">Builds the new state from the current one.</param>
	/// <param name="savedCar">The car the change saves, or <see langword="null"/> when it changes the timer only.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with what became of the change.</returns>
	private async Task<CarSaveOutcome> ChangeAsync(Func<SessionState, SessionState> change, ParkedCar? savedCar, CancellationToken cancellationToken)
	{
		var swapsBefore = Volatile.Read(ref swaps);
		var droppedBefore = Volatile.Read(ref dropped);
		var isSideUnread = shares is { Current: null };
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			// The change was meant for the car the account had when it was asked. A sign-out is no such change of car.
			if (swapsBefore != Volatile.Read(ref swaps))
			{
				// One message for everything that was lost, also when the write that found the change already reported it.
				if (droppedBefore == Volatile.Read(ref dropped))
				{
					ReportDropped();
				}

				return CarSaveOutcome.DroppedBySharing;
			}

			var lost = Volatile.Read(ref dropped);
			var before = slot.Value ?? SessionState.Empty;
			var after = change(before);
			if (after.Car is not null)
			{
				owedKind = KindAfter(before.Car, savedCar);

				// A save of a car is a write of its own; a timer change also carries what was already waiting.
				madeWithoutSide = isSideUnread || (savedCar is null && pending != PendingWrite.None && madeWithoutSide);
				pending = PendingWrite.Write;
			}

			slot.Set(slot.Revision, after, clock.GetUtcNow());

			_ = await FlushLockedAsync(cancellationToken, immediate: true).ConfigureAwait(false);

			// Another reader can have learned the side while the write was on its way and did not arrive.
			_ = await SettleSideAsync(cancellationToken).ConfigureAwait(false);
			return lost == Volatile.Read(ref dropped) ? CarSaveOutcome.Saved : CarSaveOutcome.DroppedBySharing;
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <summary>
	/// Says what the owed write changes once a change is added to it. A car of the same parking as the one the server holds is an
	/// edit; any other car is a new parking, and a new parking that never reached the server stays one however it is edited.
	/// </summary>
	/// <param name="held">The car before the change, or <see langword="null"/>.</param>
	/// <param name="saved">The car the change saves, or <see langword="null"/> when it changes the timer only.</param>
	/// <returns>What the owed write changes.</returns>
	private WriteKind KindAfter(ParkedCar? held, ParkedCar? saved)
	{
		var owed = pending == PendingWrite.Write ? owedKind : WriteKind.Timer;
		if (saved is null)
		{
			return owed;
		}

		var isEdit = slot.Revision is not null && held?.IsParkingOf(saved.Time) == true && owed != WriteKind.NewParking;
		return isEdit ? WriteKind.Edit : WriteKind.NewParking;
	}

	/// <summary>
	/// Writes the pending change; the caller holds <see cref="gate"/>.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <param name="immediate">Whether the change was just made, so that a fresh side of the shared car is enough for a known revision.</param>
	/// <returns>A task with <see langword="true"/> when nothing is pending afterwards.</returns>
	private async Task<bool> FlushLockedAsync(CancellationToken cancellationToken, bool immediate = false)
	{
		for (var attempt = 0; attempt <= MaximumConflictRetries && pending != PendingWrite.None; attempt++)
		{
			if (!await SettleSideAsync(cancellationToken).ConfigureAwait(false))
			{
				break;
			}

			// A write that waited, or that creates a car, first makes sure of the side it is written from.
			if (!await IsSideKnownAsync(force: !immediate || slot.Revision is null, cancellationToken).ConfigureAwait(false))
			{
				break;
			}

			if (pending == PendingWrite.None)
			{
				break;
			}

			var done = pending == PendingWrite.Write
				? await WriteAsync(cancellationToken).ConfigureAwait(false)
				: await DeleteAsync(cancellationToken).ConfigureAwait(false);
			if (done != Step.Retry)
			{
				return pending == PendingWrite.None;
			}
		}

		return pending == PendingWrite.None;
	}

	/// <summary>
	/// Reads the side of the shared car where sharing matters; a change of side forgets what was to be written.
	/// </summary>
	/// <param name="force">Whether to read even a fresh side.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with <see langword="false"/> when the side could not be read, so that nothing is written yet.</returns>
	private async Task<bool> IsSideKnownAsync(bool force, CancellationToken cancellationToken)
	{
		if (shares is not { IsSharingPossible: true })
		{
			return true;
		}

		var read = await shares.RefreshAsync(force && shares.IsShared, cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			LogPending(logger, read.Error.Code);
		}

		return read.IsSuccess;
	}

	/// <summary>
	/// Says whether the server said that this phone is the second person's of a shared car.
	/// </summary>
	/// <returns>Whether it did.</returns>
	private bool IsSecondPerson() => shares?.Current?.Role == CarShareRole.Member;

	/// <summary>
	/// A car, a timer or a leave that was started while the side had never been read never touches the car of another person: before it is
	/// sent, that side is learned, and a phone that turns out to be the second person's drops it. A lost car or timer is reported, a leave
	/// needs no word. Accepted limit: with sharing switched on and the read of the side failing, the write waits until the side can be read,
	/// also for people who share nothing; it then behaves as any change made without a connection.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with <see langword="false"/> when the side cannot be learned yet, so that nothing is written.</returns>
	private async Task<bool> SettleSideAsync(CancellationToken cancellationToken)
	{
		if (!madeWithoutSide || shares is null || pending == PendingWrite.None)
		{
			return true;
		}

		if (shares.Current is null)
		{
			var learned = await shares.LearnAsync(cancellationToken).ConfigureAwait(false);
			if (learned.IsFailure)
			{
				LogPending(logger, learned.Error.Code);
				return false;
			}
		}

		// While sharing does not matter nothing is read; the write stays marked in case it has to wait longer.
		if (shares.Current is null)
		{
			return true;
		}

		madeWithoutSide = false;
		if (IsSecondPerson())
		{
			if (pending == PendingWrite.Write)
			{
				ReportDropped();
			}

			Forget();
		}

		return true;
	}

	/// <summary>
	/// Writes the session in memory.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>What to do next.</returns>
	private async Task<Step> WriteAsync(CancellationToken cancellationToken)
	{
		var state = slot.Value ?? SessionState.Empty;
		if (state.Car is null)
		{
			pending = PendingWrite.None;
			return Step.Done;
		}

		var epoch = slot.Epoch;
		var put = await SendAsync(ToDocument(state.Car, state.Timer), cancellationToken).ConfigureAwait(false);
		if (epoch != slot.Epoch)
		{
			return Step.Done;
		}

		if (put.IsFailure)
		{
			LogPending(logger, put.Error.Code);
			return Step.Wait;
		}

		switch (put.Value.Outcome)
		{
			case ResourceWriteOutcome.Saved:
				slot.Set(put.Value.Revision, state, clock.GetUtcNow());
				pending = PendingWrite.None;
				return Step.Done;
			case ResourceWriteOutcome.Stale:
				return await IsSameSideAsync(epoch, cancellationToken).ConfigureAwait(false) switch
				{
					true => await ResolveConflictAsync(state.Car, cancellationToken).ConfigureAwait(false),
					false => Step.Done,
					null => Step.Wait,
				};
			default:
				Drop(put.Value.Status);
				return Step.Done;
		}
	}

	/// <summary>
	/// Sends a write, and reports it as lost when the account got another car on the way and the server did not take it.
	/// </summary>
	/// <param name="document">The session to write.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer.</returns>
	private async Task<Result<ResourceWrite>> SendAsync(ParkingSessionDocument document, CancellationToken cancellationToken)
	{
		swappedWhileSending = false;
		sending = true;
		var taken = false;
		try
		{
			var put = await client.PutAsync(document, slot.Revision, cancellationToken).ConfigureAwait(false);
			taken = put.IsSuccess && put.Value.Outcome == ResourceWriteOutcome.Saved;
			return put;
		}
		finally
		{
			// Also when the send is cancelled: a later change of car must still see the write as waiting.
			sending = false;
			if (swappedWhileSending && !taken)
			{
				ReportDropped();
			}
		}
	}

	/// <summary>
	/// Deletes the session on the server.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>What to do next.</returns>
	private async Task<Step> DeleteAsync(CancellationToken cancellationToken)
	{
		if (slot.Revision is not { } revision)
		{
			return await ReadBeforeDeleteAsync(cancellationToken).ConfigureAwait(false);
		}

		var epoch = slot.Epoch;
		var deleted = await client.DeleteAsync(revision, cancellationToken).ConfigureAwait(false);
		if (epoch != slot.Epoch)
		{
			return Step.Done;
		}

		if (deleted.IsFailure)
		{
			LogPending(logger, deleted.Error.Code);
			return Step.Wait;
		}

		switch (deleted.Value.Outcome)
		{
			case ResourceWriteOutcome.Saved:
				slot.Set(null, slot.Value, clock.GetUtcNow());
				pending = PendingWrite.None;
				return Step.Done;
			case ResourceWriteOutcome.Stale:
				var same = await IsSameSideAsync(epoch, cancellationToken).ConfigureAwait(false);
				if (same != true)
				{
					return same is null ? Step.Wait : Step.Done;
				}

				slot.Set(null, slot.Value, clock.GetUtcNow());
				return Step.Retry;
			default:
				// 404: there is no session to delete, which is the goal.
				deleteOutcome = CarLeaveOutcome.AlreadyGone;
				pending = PendingWrite.None;
				return Step.Done;
		}
	}

	/// <summary>
	/// Reads the side of the shared car after a refused write, and before a car is deleted that this phone did not know: a refusal is how
	/// a share that the other person ended shows, or sharing that was switched on again while this app kept running.
	/// </summary>
	/// <param name="epoch">The epoch of the write or the delete.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with whether the side is still the same, or <see langword="null"/> when it could not be read.</returns>
	private async Task<bool?> IsSameSideAsync(int epoch, CancellationToken cancellationToken)
	{
		if (shares is null)
		{
			return true;
		}

		var read = await shares.ConfirmAsync(cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			return null;
		}

		// The refusal can be the first time the side is read: a second person's write ends here instead of being repeated.
		_ = await SettleSideAsync(cancellationToken).ConfigureAwait(false);
		return epoch == slot.Epoch;
	}

	/// <summary>
	/// Reads the server's session before deleting it, when its revision is not known: a car parked later than the one that was left stays.
	/// It also reads the side of the shared car, and deletes nothing when that side changed or cannot be read.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>What to do next.</returns>
	private async Task<Step> ReadBeforeDeleteAsync(CancellationToken cancellationToken)
	{
		var epoch = slot.Epoch;
		var read = await client.GetAsync(null, cancellationToken).ConfigureAwait(false);
		if (epoch != slot.Epoch)
		{
			return Step.Done;
		}

		if (read.IsFailure)
		{
			LogPending(logger, read.Error.Code);
			return Step.Wait;
		}

		if (read.Value.Outcome != ResourceReadOutcome.Found)
		{
			deleteOutcome = serverHeldCar ? CarLeaveOutcome.AlreadyGone : CarLeaveOutcome.Removed;
			pending = PendingWrite.None;
			return Step.Done;
		}

		if (ToCar(read.Value.Document!).IsParkedAfter(leftParkedAt))
		{
			deleteOutcome = CarLeaveOutcome.NewerCar;
			Adopt(read.Value.Revision, read.Value.Document!);
			return Step.Done;
		}

		// With the revision just read the server would refuse nothing, so the side is asked for here.
		var same = await IsSameSideAsync(epoch, cancellationToken).ConfigureAwait(false);
		if (same != true)
		{
			return same is null ? Step.Wait : Step.Done;
		}

		slot.Set(read.Value.Revision, slot.Value, clock.GetUtcNow());
		return Step.Retry;
	}

	/// <summary>
	/// Reads the server's session after a <c>412</c> and decides between the two: the newer <c>parkedAt</c> wins. An edit of a car and a
	/// change of the timer are dropped when the server holds no car or another parking; the timer alone is put on the server's car.
	/// </summary>
	/// <param name="ours">The car of the pending write.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>What to do next.</returns>
	private async Task<Step> ResolveConflictAsync(ParkedCar ours, CancellationToken cancellationToken)
	{
		var epoch = slot.Epoch;
		var read = await client.GetAsync(null, cancellationToken).ConfigureAwait(false);
		if (epoch != slot.Epoch)
		{
			return Step.Done;
		}

		if (read.IsFailure)
		{
			LogPending(logger, read.Error.Code);
			return Step.Wait;
		}

		if (read.Value.Outcome != ResourceReadOutcome.Found)
		{
			if (owedKind == WriteKind.NewParking)
			{
				slot.Set(null, slot.Value, clock.GetUtcNow());
				return Step.Retry;
			}

			LogServerWon(logger);
			slot.Set(null, SessionState.Empty, clock.GetUtcNow());
			pending = PendingWrite.None;
			return Step.Done;
		}

		var theirs = read.Value.Document!;
		var theirCar = ToCar(theirs);
		if (theirs.ParkedAt > ours.Time || (owedKind != WriteKind.NewParking && !theirCar.IsParkingOf(ours.Time)))
		{
			Adopt(read.Value.Revision, theirs);
			return Step.Done;
		}

		var state = slot.Value ?? SessionState.Empty;
		var merged = owedKind == WriteKind.Timer ? state with { Car = theirCar with { Status = ours.Status } } : state;
		slot.Set(read.Value.Revision, merged, clock.GetUtcNow());
		return Step.Retry;
	}

	/// <summary>
	/// Takes the server's session in place of the owed write.
	/// </summary>
	/// <param name="revision">The revision of the server's session.</param>
	/// <param name="theirs">The server's session.</param>
	private void Adopt(long? revision, ParkingSessionDocument theirs)
	{
		LogServerWon(logger);
		slot.Set(revision, new SessionState(ToCar(theirs), ToTimer(theirs.Timer)), clock.GetUtcNow());
		pending = PendingWrite.None;
	}

	/// <summary>
	/// Drops a write that the server refused for good and forgets the copy, so that the next read shows the server's state.
	/// </summary>
	/// <param name="status">The HTTP status of the refusal.</param>
	private void Drop(int status)
	{
		LogRefused(logger, status);
		pending = PendingWrite.None;
		slot.Forget();
	}

	/// <summary>
	/// Builds the document of the session.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <param name="timer">The timer, or <see langword="null"/>.</param>
	/// <returns>The document; the decision is not sent.</returns>
	private static ParkingSessionDocument ToDocument(ParkedCar car, ParkingTimer? timer)
	{
		return new ParkingSessionDocument(
			car.Time,
			car.Point.Latitude,
			car.Point.Longitude,
			car.AccuracyMetres is >= 0 and <= MaximumAccuracyMetres ? car.AccuracyMetres : null,
			string.IsNullOrWhiteSpace(car.Where) ? null : car.Where,
			null,
			timer is null ? null : new TimerDocument(timer.End, timer.Minutes),
			car.SpaceConfirmed && !car.IsInCarPark,
			car.IsInCarPark ? car.PlaceKind.ToString() : null);
	}

	/// <summary>
	/// Reads the car of a document.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The car; its sentence is empty, because the server keeps codes only.</returns>
	private static ParkedCar ToCar(ParkingSessionDocument document)
	{
		return new ParkedCar(new GeoPoint(document.Latitude, document.Longitude), document.ParkedAt, string.Empty, document.PlaceLabel ?? string.Empty, document.AccuracyMeters, document.SpaceConfirmed, ToPlaceKind(document.PlaceKind));
	}

	/// <summary>
	/// Reads the kind of place of a document.
	/// </summary>
	/// <param name="code">The code, or <see langword="null"/> on the street.</param>
	/// <returns>The kind; a code that this version does not know reads as the street, where the rules are shown.</returns>
	private static ParkingPlaceKind ToPlaceKind(string? code) => code switch
	{
		nameof(ParkingPlaceKind.CarParkGuessed) => ParkingPlaceKind.CarParkGuessed,
		nameof(ParkingPlaceKind.CarParkConfirmed) => ParkingPlaceKind.CarParkConfirmed,
		_ => ParkingPlaceKind.Street,
	};

	/// <summary>
	/// Reads the timer of a document.
	/// </summary>
	/// <param name="timer">The timer document, or <see langword="null"/>.</param>
	/// <returns>The timer, or <see langword="null"/>.</returns>
	private static ParkingTimer? ToTimer(TimerDocument? timer) => timer is null ? null : new ParkingTimer(timer.End, timer.Minutes);
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : What the owed write changes.
	/// </summary>
	private enum WriteKind
	{
		/// <summary>
		/// The timer only.
		/// </summary>
		Timer = 0,

		/// <summary>
		/// The car of a parking the server holds.
		/// </summary>
		Edit = 1,

		/// <summary>
		/// A parking the server does not hold, which the write creates.
		/// </summary>
		NewParking = 2,
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : What a write step decided.
	/// </summary>
	private enum Step
	{
		/// <summary>
		/// The step ended; look at <see cref="pending"/>.
		/// </summary>
		Done = 0,

		/// <summary>
		/// The server cannot be reached; the write stays pending.
		/// </summary>
		Wait = 1,

		/// <summary>
		/// The revision changed; try again.
		/// </summary>
		Retry = 2,
	}
	#endregion
}
