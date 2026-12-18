namespace ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Thrown by a refresh job when its run failed for a reason a later attempt can fix, so Hangfire retries the job; any
///              other exception is not retried. The message names the failure codes and never carries data.
/// </summary>
public sealed class TransientRefreshFailureException : Exception
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="TransientRefreshFailureException"/> class.
	/// </summary>
	public TransientRefreshFailureException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TransientRefreshFailureException"/> class.
	/// </summary>
	/// <param name="message">The message.</param>
	public TransientRefreshFailureException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TransientRefreshFailureException"/> class.
	/// </summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public TransientRefreshFailureException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TransientRefreshFailureException"/> class for the codes of the failed steps.
	/// </summary>
	/// <param name="codes">The failure codes of the steps.</param>
	/// <returns>The exception.</returns>
	public static TransientRefreshFailureException ForCodes(IEnumerable<string> codes)
	{
		ArgumentNullException.ThrowIfNull(codes);
		return new TransientRefreshFailureException($"The refresh run failed transiently: {string.Join(", ", codes)}"); // not-user-text: diagnostic of the jobs host, logged and never shown
	}
	#endregion
}
