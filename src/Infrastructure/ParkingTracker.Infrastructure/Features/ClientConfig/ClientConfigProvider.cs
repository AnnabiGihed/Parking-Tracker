using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Services;
using ParkingTracker.Contracts.Features.ClientConfig;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Infrastructure.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IClientConfigProvider"/> over <c>GET client-config</c> (architecture 5.9). It starts from the built-in default
///              (<c>Upstream</c>, minimum version <c>0.0.0</c>, the maximum ages of the freshness policy), replaces it with the copy
///              kept on the phone and then with every good answer of the server, which the host asks for after a sign-in, at start-up
///              and on resume through the HTTP client of the signed-in user. A failed refresh (no network, a 401, an error status, an
///              unreadable answer) keeps what the phone has. A value is used and kept only when it passes the checks: a known mode, a
///              minimum version that <see cref="MinimumVersionRule"/> accepts and maximum ages above zero; otherwise the whole answer is
///              dropped and, for a kept copy that fails them, the default stays. The instance is shared by the whole app.
/// </summary>
internal sealed partial class ClientConfigProvider : IClientConfigProvider, IDisposable
{
	#region Constants
	/// <summary>
	/// The name of the HTTP client that adds the bearer token.
	/// </summary>
	public const string ClientName = "client-config";

	/// <summary>
	/// The route of the endpoint.
	/// </summary>
	private const string Route = "api/v1/client-config";
	#endregion

	#region Fields
	/// <summary>
	/// Lets the load of the kept copy and one refresh run at a time.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// Creates the HTTP client of the signed-in user.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// Keeps the last good answer.
	/// </summary>
	private readonly IClientConfigCache cache;

	/// <summary>
	/// The version of the running app, which the minimum version is checked against.
	/// </summary>
	private readonly IAppVersion appVersion;

	/// <summary>
	/// The log of the app.
	/// </summary>
	private readonly ILogger<ClientConfigProvider> logger;

	/// <summary>
	/// Whether the kept copy was loaded.
	/// </summary>
	private bool initialized;

	/// <summary>
	/// Whether <see cref="Pin"/> fixed the configuration, so that nothing replaces it for the rest of the run.
	/// </summary>
	private bool pinned;

	/// <summary>
	/// The configuration in force; replaced as a whole, so that a reader sees one consistent value.
	/// </summary>
	private volatile ClientConfigSnapshot current = ClientConfigSnapshot.Default;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ClientConfigProvider"/> class.
	/// </summary>
	/// <param name="clients">Creates the HTTP client of the signed-in user.</param>
	/// <param name="cache">Keeps the last good answer.</param>
	/// <param name="appVersion">The version of the running app.</param>
	/// <param name="logger">The log of the app.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public ClientConfigProvider(IHttpClientFactory clients, IClientConfigCache cache, IAppVersion appVersion, ILogger<ClientConfigProvider> logger)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(cache);
		ArgumentNullException.ThrowIfNull(appVersion);
		ArgumentNullException.ThrowIfNull(logger);
		this.clients = clients;
		this.cache = cache;
		this.appVersion = appVersion;
		this.logger = logger;
	}
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? Changed;
	#endregion

	#region IClientConfigProvider Implementation
	/// <inheritdoc />
	public ClientConfigSnapshot Current => current;

	/// <inheritdoc />
	public bool IsUpdateRequired => MinimumVersionRule.IsUpdateRequired(appVersion.Current, current.MinimumAppVersion);

	/// <inheritdoc />
	public async Task InitializeAsync(CancellationToken cancellationToken = default)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (initialized)
			{
				return;
			}

			initialized = true;
			var kept = await ReadKeptCopyAsync().ConfigureAwait(false);
			if (kept is not null && !pinned)
			{
				Replace(kept);
			}
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <inheritdoc />
	public async Task RefreshAsync(CancellationToken cancellationToken = default)
	{
		await InitializeAsync(cancellationToken).ConfigureAwait(false);
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (pinned)
			{
				return;
			}

			var answer = await FetchAsync(cancellationToken).ConfigureAwait(false);
			var snapshot = answer is null ? null : ToSnapshot(answer);
			if (answer is null || snapshot is null)
			{
				return;
			}

			Replace(snapshot);
			await KeepAsync(answer).ConfigureAwait(false);
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <inheritdoc />
	public void Pin(ClientConfigSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		pinned = true;
		Replace(snapshot);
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
	/// Replaces the configuration in force and tells the listeners when it changed.
	/// </summary>
	/// <param name="snapshot">The new configuration.</param>
	private void Replace(ClientConfigSnapshot snapshot)
	{
		current = snapshot;
		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Reads the kept copy and applies the same checks as to an answer of the server.
	/// </summary>
	/// <returns>A task with the configuration of the copy, or <see langword="null"/> when there is none or it is corrupt or fails a check.</returns>
	private async Task<ClientConfigSnapshot?> ReadKeptCopyAsync()
	{
#pragma warning disable CA1031 // A kept copy that cannot be read is the same as none: the default applies, whatever the storage or the JSON did.
		try
		{
			var json = await cache.ReadAsync().ConfigureAwait(false);
			var answer = string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize(json, ClientConfigJsonContext.Default.ClientConfigResponse);
			return answer is null ? null : ToSnapshot(answer);
		}
		catch (Exception exception)
		{
			LogCopyUnreadable(logger, exception);
			return null;
		}
#pragma warning restore CA1031
	}

	/// <summary>
	/// Keeps an answer that passed the checks; a failure to keep it is logged and does not matter until the next start.
	/// </summary>
	/// <param name="answer">The answer.</param>
	/// <returns>A task that completes when the answer was kept or the attempt failed.</returns>
	private async Task KeepAsync(ClientConfigResponse answer)
	{
#pragma warning disable CA1031 // The configuration is already in force; failing to keep a copy only costs an offline start the default.
		try
		{
			await cache.WriteAsync(JsonSerializer.Serialize(answer, ClientConfigJsonContext.Default.ClientConfigResponse)).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogCopyNotKept(logger, exception);
		}
#pragma warning restore CA1031
	}

	/// <summary>
	/// Asks the server for the configuration of the signed-in user.
	/// </summary>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task with the answer, or <see langword="null"/> when the call failed for any reason other than a cancel by the caller.</returns>
	private async Task<ClientConfigResponse?> FetchAsync(CancellationToken cancellationToken)
	{
		try
		{
			using var http = clients.CreateClient(ClientName);
			using var response = await http.GetAsync(new Uri(Route, UriKind.Relative), cancellationToken).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode)
			{
				LogRefreshRefused(logger, (int)response.StatusCode);
				return null;
			}

			return await response.Content.ReadFromJsonAsync(ClientConfigJsonContext.Default.ClientConfigResponse, cancellationToken).ConfigureAwait(false);
		}
#pragma warning disable CA1031 // Any failure of the call, of the token refresh or of reading the answer keeps the configuration in force; only a cancel by the caller is excluded.
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
		{
			LogRefreshFailed(logger, exception);
			return null;
		}
	}

	/// <summary>
	/// Applies the checks to an answer.
	/// </summary>
	/// <param name="answer">The answer of the server or the kept copy.</param>
	/// <returns>The configuration, or <see langword="null"/> when the mode is unknown, the minimum version fails the guards or an age is not positive.</returns>
	private ClientConfigSnapshot? ToSnapshot(ClientConfigResponse answer)
	{
		if (string.IsNullOrEmpty(answer.DataSourceMode) || !char.IsLetter(answer.DataSourceMode[0]) || !Enum.TryParse(answer.DataSourceMode, ignoreCase: false, out DataSourceMode mode) || !Enum.IsDefined(mode))
		{
			return null;
		}

		var minimum = MinimumVersionRule.TryAccept(answer.MinimumAppVersion, appVersion.Current);
		var ages = ToAges(answer.MaximumAges);
		return minimum is null || ages is null ? null : new ClientConfigSnapshot(mode, minimum, ages);
	}

	/// <summary>
	/// Reads the maximum ages. Sources the answer leaves out keep the age of the freshness policy.
	/// </summary>
	/// <param name="seconds">The maximum age in seconds of each source named in the answer.</param>
	/// <returns>The ages of every source, or <see langword="null"/> when one is not positive.</returns>
	private static Dictionary<string, TimeSpan>? ToAges(IReadOnlyDictionary<string, int>? seconds)
	{
		var ages = ClientConfigSnapshot.Default.MaximumAges.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
		if (seconds is null)
		{
			return ages;
		}

		foreach (var (source, value) in seconds)
		{
			if (value <= 0)
			{
				return null;
			}

			if (Enum.TryParse<SourceKind>(source, ignoreCase: false, out _))
			{
				ages[source] = TimeSpan.FromSeconds(value);
			}
		}

		return ages;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a refresh the server answered with an error status.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="status">The HTTP status.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Client configuration refresh answered HTTP {Status}; keeping the current configuration")]
	private static partial void LogRefreshRefused(ILogger logger, int status);

	/// <summary>
	/// Logs a refresh that failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Client configuration refresh failed; keeping the current configuration")]
	private static partial void LogRefreshFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs a kept copy that could not be read.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The kept client configuration could not be read; using the default")]
	private static partial void LogCopyUnreadable(ILogger logger, Exception exception);

	/// <summary>
	/// Logs a copy that could not be kept.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The client configuration could not be kept on the phone")]
	private static partial void LogCopyNotKept(ILogger logger, Exception exception);
	#endregion
}
