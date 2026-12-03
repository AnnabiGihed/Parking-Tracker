using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using ParkingTracker.RefreshJobs.Features.Hosting;

namespace ParkingTracker.RefreshJobs.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Limits the requests in flight to one upstream host across the whole process, whatever job sends them (architecture
///              5.6): two by default, so two jobs that overlap still send at most two requests to a host. A gate is kept per host
///              and port.
/// </summary>
public sealed class UpstreamHostGate
{
	#region Fields
	/// <summary>
	/// The number of requests allowed in flight to one host.
	/// </summary>
	private readonly int limit;

	/// <summary>
	/// The semaphore of each host.
	/// </summary>
	private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new(StringComparer.OrdinalIgnoreCase);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="UpstreamHostGate"/> class.
	/// </summary>
	/// <param name="options">The settings of the host.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public UpstreamHostGate(IOptions<RefreshJobsOptions> options)
	{
		ArgumentNullException.ThrowIfNull(options);
		limit = options.Value.Upstream.MaxConcurrentRequestsPerHost;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Waits until a request to the host of an address may start.
	/// </summary>
	/// <param name="address">The address of the request.</param>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>A task with the place; disposing it frees the place.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="address"/> is <see langword="null"/>.</exception>
	public async Task<IDisposable> EnterAsync(Uri address, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(address);
		var gate = gates.GetOrAdd($"{address.IdnHost}:{address.Port}", _ => new SemaphoreSlim(limit, limit));
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		return new Place(gate);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A place in the gate of a host; disposing it frees the place once.
	/// </summary>
	private sealed class Place : IDisposable
	{
		#region Fields
		/// <summary>
		/// The semaphore of the host, or <see langword="null"/> once the place was freed.
		/// </summary>
		private SemaphoreSlim? gate;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Place"/> class.
		/// </summary>
		/// <param name="gate">The semaphore of the host.</param>
		public Place(SemaphoreSlim gate)
		{
			this.gate = gate;
		}
		#endregion

		#region IDisposable Implementation
		/// <inheritdoc />
		public void Dispose()
		{
			_ = Interlocked.Exchange(ref gate, null)?.Release();
		}
		#endregion
	}
	#endregion
}
