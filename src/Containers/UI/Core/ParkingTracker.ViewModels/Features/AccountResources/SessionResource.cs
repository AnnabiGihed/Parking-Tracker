using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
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
///              new revision. A refusal that a retry does not fix drops the write, forgets the copy and logs the status only. The decision of the
///              session is not sent: the phone keeps the sentence it showed in memory only.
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
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SessionResource"/> class.
	/// </summary>
	/// <param name="client">The port of the session.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SessionResource(IParkingSessionClient client, TimeProvider clock, ILogger<SessionResource> logger)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.client = client;
		this.clock = clock;
		this.logger = logger;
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
	/// Logs that the session of another phone won.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "The server holds a newer parking session; it replaces the pending write")]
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
	/// Saves the car; a running timer is kept when it ends after the car was parked.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the change is in memory and the write was tried.</returns>
	public Task ChangeAsync(ParkedCar car, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(car);
		return ChangeAsync(state => new SessionState(car, state.Timer is { } timer && timer.End > car.Time ? timer : null), cancellationToken);
	}

	/// <summary>
	/// Starts or stops the timer; a timer without a car stays in memory.
	/// </summary>
	/// <param name="timer">The timer, or <see langword="null"/> to stop it.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the change is in memory and the write was tried.</returns>
	public Task ChangeAsync(ParkingTimer? timer, CancellationToken cancellationToken = default)
	{
		return ChangeAsync(state => state with { Timer = timer }, cancellationToken);
	}

	/// <summary>
	/// Forgets the car; the timer is left to its own stop, as it always was.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the change is in memory and the delete was tried.</returns>
	public Task ClearCarAsync(CancellationToken cancellationToken = default)
	{
		return ChangeAsync(state => state with { Car = null }, cancellationToken);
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
		pending = PendingWrite.None;
		slot.Forget();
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
	/// Changes the state in memory, marks the write that is owed and tries it once.
	/// </summary>
	/// <param name="change">Builds the new state from the current one.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the write was tried.</returns>
	private async Task ChangeAsync(Func<SessionState, SessionState> change, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			var before = slot.Value ?? SessionState.Empty;
			var after = change(before);
			slot.Set(slot.Revision, after, clock.GetUtcNow());
			if (after.Car is not null)
			{
				pending = PendingWrite.Write;
			}
			else if (before.Car is not null || pending == PendingWrite.Write)
			{
				// The server may hold a session that this change removes; when it holds none, the delete finds that out and ends.
				pending = PendingWrite.Delete;
			}

			_ = await FlushLockedAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <summary>
	/// Writes the pending change; the caller holds <see cref="gate"/>.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when nothing is pending afterwards.</returns>
	private async Task<bool> FlushLockedAsync(CancellationToken cancellationToken)
	{
		for (var attempt = 0; attempt <= MaximumConflictRetries && pending != PendingWrite.None; attempt++)
		{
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

		var put = await client.PutAsync(ToDocument(state.Car, state.Timer), slot.Revision, cancellationToken).ConfigureAwait(false);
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
				return await ResolveConflictAsync(state.Car, cancellationToken).ConfigureAwait(false);
			default:
				Drop(put.Value.Status);
				return Step.Done;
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
			var read = await client.GetAsync(null, cancellationToken).ConfigureAwait(false);
			if (read.IsFailure)
			{
				LogPending(logger, read.Error.Code);
				return Step.Wait;
			}

			if (read.Value.Outcome != ResourceReadOutcome.Found)
			{
				pending = PendingWrite.None;
				return Step.Done;
			}

			slot.Set(read.Value.Revision, slot.Value, clock.GetUtcNow());
			return Step.Retry;
		}

		var deleted = await client.DeleteAsync(revision, cancellationToken).ConfigureAwait(false);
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
				slot.Set(null, slot.Value, clock.GetUtcNow());
				return Step.Retry;
			default:
				// 404: there is no session to delete, which is the goal.
				pending = PendingWrite.None;
				return Step.Done;
		}
	}

	/// <summary>
	/// Reads the server's session after a <c>412</c> and decides between the two: the newer <c>parkedAt</c> wins.
	/// </summary>
	/// <param name="ours">The car of the pending write.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>What to do next.</returns>
	private async Task<Step> ResolveConflictAsync(ParkedCar ours, CancellationToken cancellationToken)
	{
		var read = await client.GetAsync(null, cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			LogPending(logger, read.Error.Code);
			return Step.Wait;
		}

		if (read.Value.Outcome != ResourceReadOutcome.Found)
		{
			slot.Set(null, slot.Value, clock.GetUtcNow());
			return Step.Retry;
		}

		var theirs = read.Value.Document!;
		if (theirs.ParkedAt > ours.Time)
		{
			LogServerWon(logger);
			slot.Set(read.Value.Revision, new SessionState(ToCar(theirs), ToTimer(theirs.Timer)), clock.GetUtcNow());
			pending = PendingWrite.None;
			return Step.Done;
		}

		slot.Set(read.Value.Revision, slot.Value, clock.GetUtcNow());
		return Step.Retry;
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
