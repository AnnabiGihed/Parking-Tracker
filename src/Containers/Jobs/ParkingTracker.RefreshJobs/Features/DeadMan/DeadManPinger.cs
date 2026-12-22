using Microsoft.Extensions.Options;
using ParkingTracker.RefreshJobs.Features.Upstream;

namespace ParkingTracker.RefreshJobs.Features.DeadMan;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Sends the dead-man ping of a check after a run that succeeded (architecture 5.6, section 7.2): one GET, no retry. An empty
///              value, or one that is not an absolute https address, means no ping. A ping that fails is logged as a warning without the
///              address, which is a secret, and never changes the run.
/// </summary>
public sealed partial class DeadManPinger
{
	#region Fields
	/// <summary>
	/// Makes the client of the pings.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// The URLs of the checks.
	/// </summary>
	private readonly IOptions<DeadManOptions> options;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<DeadManPinger> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeadManPinger"/> class.
	/// </summary>
	/// <param name="clients">Makes the client of the pings.</param>
	/// <param name="options">The URLs of the checks.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public DeadManPinger(IHttpClientFactory clients, IOptions<DeadManOptions> options, ILogger<DeadManPinger> logger)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(logger);
		this.clients = clients;
		this.options = options;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Pings the check with a key, when it has a URL.
	/// </summary>
	/// <param name="key">The key of the check, <c>Region</c>, <c>Roadworks</c>, <c>CityDocuments</c>, <c>VehicleModels</c>, <c>Municipalities</c> or <c>bruxelles</c> (<see cref="DeadManOptions.BruxellesKey"/>); any other key has no check.</param>
	/// <param name="cancellationToken">Cancels the ping.</param>
	/// <returns>A task that completes when the ping was sent, skipped or failed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public async Task PingAsync(string key, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(key);
		var text = UrlOf(key);
		if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var address) || !string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
		{
			return;
		}

		try
		{
			using var response = await clients.CreateClient(UpstreamHttpRegistration.DeadManClientName).GetAsync(address, cancellationToken).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode)
			{
				LogFailed(key, (int)response.StatusCode);
			}
		}
		catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
		{
			LogFailed(key, 0);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds the URL of the check with a key.
	/// The municipalities other than Bruxelles share the <c>Municipalities</c> check; Bruxelles has its own.
	/// </summary>
	/// <param name="key">The key of the check.</param>
	/// <returns>The URL, or <see langword="null"/> when the key has no check.</returns>
	private string? UrlOf(string key)
	{
		var urls = options.Value;
		if (string.Equals(key, nameof(DeadManOptions.Roadworks), StringComparison.Ordinal))
		{
			return urls.Roadworks;
		}

		if (string.Equals(key, nameof(DeadManOptions.CityDocuments), StringComparison.Ordinal))
		{
			return urls.CityDocuments;
		}

		if (string.Equals(key, nameof(DeadManOptions.VehicleModels), StringComparison.Ordinal))
		{
			return urls.VehicleModels;
		}

		if (string.Equals(key, DeadManOptions.BruxellesKey, StringComparison.Ordinal))
		{
			return urls.Bruxelles;
		}

		if (string.Equals(key, nameof(DeadManOptions.Municipalities), StringComparison.Ordinal))
		{
			return urls.Municipalities;
		}

		return string.Equals(key, nameof(DeadManOptions.Region), StringComparison.Ordinal) ? urls.Region : null;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a ping that did not reach its check.
	/// </summary>
	/// <param name="key">The key of the check.</param>
	/// <param name="status">The HTTP status, or 0 when there was no answer.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The dead-man ping of {Key} failed (status {Status})")]
	private partial void LogFailed(string key, int status);
	#endregion
}
