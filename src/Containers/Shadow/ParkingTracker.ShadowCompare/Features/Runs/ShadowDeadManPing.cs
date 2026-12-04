namespace ParkingTracker.ShadowCompare.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Pings the dead-man check of the comparison with one GET, no retry. The address is read from <c>DeadMan:Shadow</c>, which the
///              secret file <c>deadman_shadow_url</c> fills; an empty value, or one that is not an absolute https address, means no ping.
///              A failed ping is logged without the address, which is a secret, and never changes the run.
/// </summary>
public sealed partial class ShadowDeadManPing : IShadowPing
{
	#region Constants
	/// <summary>
	/// The configuration key of the address.
	/// </summary>
	public const string ConfigurationKey = "DeadMan:Shadow";

	/// <summary>
	/// The seconds a ping may take.
	/// </summary>
	private const int TimeoutSeconds = 10;
	#endregion

	#region Fields
	/// <summary>
	/// Makes the client of the ping.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// The configuration that holds the address.
	/// </summary>
	private readonly IConfiguration configuration;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ShadowDeadManPing> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ShadowDeadManPing"/> class.
	/// </summary>
	/// <param name="clients">Makes the client of the ping.</param>
	/// <param name="configuration">The configuration that holds the address.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ShadowDeadManPing(IHttpClientFactory clients, IConfiguration configuration, ILogger<ShadowDeadManPing> logger)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(configuration);
		ArgumentNullException.ThrowIfNull(logger);
		this.clients = clients;
		this.configuration = configuration;
		this.logger = logger;
	}
	#endregion

	#region IShadowPing Implementation
	/// <inheritdoc />
	public async Task PingAsync(CancellationToken cancellationToken)
	{
		var text = configuration[ConfigurationKey];
		if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var address) || !string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
		{
			return;
		}

		try
		{
			using var client = clients.CreateClient();
			client.Timeout = TimeSpan.FromSeconds(TimeoutSeconds);
			using var response = await client.GetAsync(address, cancellationToken).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode)
			{
				LogFailed((int)response.StatusCode);
			}
		}
		catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
		{
			LogFailed(0);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a ping that did not reach its check.
	/// </summary>
	/// <param name="status">The HTTP status, or 0 when there was no answer.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The dead-man ping of the shadow comparison failed (status {Status})")]
	private partial void LogFailed(int status);
	#endregion
}
