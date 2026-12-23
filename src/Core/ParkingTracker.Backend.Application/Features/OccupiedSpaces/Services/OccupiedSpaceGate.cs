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
		var taken = locks[(accountId.GetHashCode() & int.MaxValue) % LockCount];
		await taken.WaitAsync(cancellationToken).ConfigureAwait(false);
		return new Entry(taken);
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

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A taken lock, freed once however often it is disposed.
	/// </summary>
	private sealed class Entry : IDisposable
	{
		#region Fields
		/// <summary>
		/// The lock, or <see langword="null"/> once it was freed.
		/// </summary>
		private SemaphoreSlim? taken;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Entry"/> class.
		/// </summary>
		/// <param name="taken">The lock that was taken.</param>
		public Entry(SemaphoreSlim taken)
		{
			this.taken = taken;
		}
		#endregion

		#region IDisposable Implementation
		/// <inheritdoc />
		public void Dispose()
		{
			_ = Interlocked.Exchange(ref taken, null)?.Release();
		}
		#endregion
	}
	#endregion
}
