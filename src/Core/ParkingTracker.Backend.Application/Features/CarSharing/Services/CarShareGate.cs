namespace ParkingTracker.Backend.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Lets one change of the shares at a time run (ADR-0058): no database rule stops two accounts from joining each other at
///              the same moment, so a code and a join check and save while they hold it. It is taken before a car's gate. It works
///              within one instance of the API, as ADR-0054 already requires.
/// </summary>
public sealed class CarShareGate : IDisposable
{
	#region Fields
	/// <summary>
	/// The one lock of all shares.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);
	#endregion

	#region Public Methods
	/// <summary>
	/// Waits for the gate.
	/// </summary>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>A task with the entry, which leaves the gate when it is disposed.</returns>
	public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		return new Entry(gate);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		gate.Dispose();
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One entry of the gate, released once.
	/// </summary>
	private sealed class Entry : IDisposable
	{
		#region Fields
		/// <summary>
		/// The lock, or <see langword="null"/> once released.
		/// </summary>
		private SemaphoreSlim? taken;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Entry"/> class.
		/// </summary>
		/// <param name="taken">The lock.</param>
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
