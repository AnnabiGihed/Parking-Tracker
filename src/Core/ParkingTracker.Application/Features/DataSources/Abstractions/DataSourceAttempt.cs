namespace ParkingTracker.Application.Features.DataSources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One run of a decision on one path (<see cref="DataSourcePath"/>), as the mode-switching source clients see it. The clients of
///              the ports read <see cref="Path"/> to pick their source and call <see cref="RecordFailure"/> when the API answered that
///              data is out of date or unavailable, so that <c>DataSourceFallbackBehavior</c> can run the whole decision again on the
///              other path instead of mixing the two. Ports are called in parallel, so recording is thread-safe.
/// </summary>
public sealed class DataSourceAttempt : IDisposable
{
	#region Fields
	/// <summary>
	/// Guards <see cref="failures"/>, which parallel calls of ports write.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The codes of the failures recorded so far.
	/// </summary>
	private readonly List<string> failures = [];

	/// <summary>
	/// What to do when the attempt ends.
	/// </summary>
	private readonly Action<DataSourceAttempt> onDispose;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DataSourceAttempt"/> class.
	/// </summary>
	/// <param name="path">The path the decision reads from.</param>
	/// <param name="onDispose">Called once when the attempt ends, so that the choice restores the attempt that was active before.</param>
	/// <exception cref="ArgumentNullException"><paramref name="onDispose"/> is <see langword="null"/>.</exception>
	public DataSourceAttempt(DataSourcePath path, Action<DataSourceAttempt> onDispose)
	{
		ArgumentNullException.ThrowIfNull(onDispose);
		Path = path;
		this.onDispose = onDispose;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the path the decision reads from.
	/// </summary>
	public DataSourcePath Path { get; }

	/// <summary>
	/// Gets a value indicating whether a source failed on the API during this attempt.
	/// </summary>
	public bool HasFailed
	{
		get
		{
			lock (gate)
			{
				return failures.Count > 0;
			}
		}
	}

	/// <summary>
	/// Gets the codes of the failures recorded so far, in the order they were recorded.
	/// </summary>
	public IReadOnlyList<string> Failures
	{
		get
		{
			lock (gate)
			{
				return [.. failures];
			}
		}
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Records that a source could not be read from the API.
	/// </summary>
	/// <param name="code">The code of the failure, <c>ParkingApi.Stale</c> or <c>ParkingApi.Unavailable</c>.</param>
	/// <exception cref="ArgumentException"><paramref name="code"/> is empty.</exception>
	public void RecordFailure(string code)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(code);
		lock (gate)
		{
			failures.Add(code);
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		onDispose(this);
	}
	#endregion
}
