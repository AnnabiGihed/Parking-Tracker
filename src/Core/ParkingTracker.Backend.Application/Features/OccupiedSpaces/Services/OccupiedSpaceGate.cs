namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Lets one request at a time change the occupied space of an account (ADR-0054). The consent and the parking session are two rows,
///              so without it a save that read the consent could take a space after the withdrawal looked for one, and nothing would free it.
///              It is memory of one process, like the contribution ledger, because the API runs as one instance. Accounts share a fixed number
///              of locks, so the memory does not grow; two accounts on one lock only wait for each other.
/// </summary>
public sealed class OccupiedSpaceGate : IDisposable
{
	#region Constants
	/// <summary>
	/// The number of locks the accounts share.
	/// </summary>
	private const int LockCount = 64;
	#endregion

	#region Fields
	/// <summary>
	/// The locks.
	/// </summary>
	private readonly SemaphoreSlim[] locks = [.. Enumerable.Range(0, LockCount).Select(_ => new SemaphoreSlim(1, 1))];
	#endregion

	#region Public Methods
	/// <summary>
	/// Waits for the lock of an account.
	/// </summary>
	/// <param name="accountId">The identifier of the account.</param>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>The entry; disposing it frees the lock.</returns>
	public async Task<IDisposable> EnterAsync(Guid accountId, CancellationToken cancellationToken)
	{
		var taken = locks[IndexOf(accountId)];
		await taken.WaitAsync(cancellationToken).ConfigureAwait(false);
		return new Entry(taken);
	}

	/// <summary>
	/// Waits for the locks of two accounts, for a change that touches both. The locks are taken in the order of their index, so two
	/// such changes never wait for each other in a circle, and only once when both accounts share one.
	/// </summary>
	/// <param name="firstAccountId">The identifier of one account.</param>
	/// <param name="secondAccountId">The identifier of the other account.</param>
	/// <param name="cancellationToken">Cancels the waits; a lock already taken is freed.</param>
	/// <returns>The entry; disposing it frees both locks.</returns>
	public async Task<IDisposable> EnterAsync(Guid firstAccountId, Guid secondAccountId, CancellationToken cancellationToken)
	{
		var first = IndexOf(firstAccountId);
		var second = IndexOf(secondAccountId);
		var lower = locks[Math.Min(first, second)];
		await lower.WaitAsync(cancellationToken).ConfigureAwait(false);
		if (first == second)
		{
			return new Entry(lower);
		}

		var higher = locks[Math.Max(first, second)];
		var held = false;
		try
		{
			await higher.WaitAsync(cancellationToken).ConfigureAwait(false);
			held = true;
			return new Entry(higher, lower);
		}
		finally
		{
			if (!held)
			{
				_ = lower.Release();
			}
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		foreach (var held in locks)
		{
			held.Dispose();
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives the lock of an account.
	/// </summary>
	/// <param name="accountId">The identifier of the account.</param>
	/// <returns>The index of the lock.</returns>
	private static int IndexOf(Guid accountId) => (accountId.GetHashCode() & int.MaxValue) % LockCount;
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The taken locks, freed once however often the entry is disposed.
	/// </summary>
	private sealed class Entry : IDisposable
	{
		#region Fields
		/// <summary>
		/// The locks in the order they are freed, or <see langword="null"/> once they were freed.
		/// </summary>
		private SemaphoreSlim[]? taken;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Entry"/> class.
		/// </summary>
		/// <param name="taken">The locks that were taken, the last one first.</param>
		public Entry(params SemaphoreSlim[] taken)
		{
			this.taken = taken;
		}
		#endregion

		#region IDisposable Implementation
		/// <inheritdoc />
		public void Dispose()
		{
			foreach (var held in Interlocked.Exchange(ref taken, null) ?? [])
			{
				_ = held.Release();
			}
		}
		#endregion
	}
	#endregion
}
