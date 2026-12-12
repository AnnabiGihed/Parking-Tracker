using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Serves <see cref="IReferenceData"/> from <c>GET /api/v1/reference-data</c> (ADR-0043). The set is held in memory for the life of the
///              process and revalidated with the strong entity tag of the server once an hour: a <c>304</c> keeps the copy, a <c>200</c> replaces
///              it. Any other outcome is a failure with the code <c>ReferenceData.Unavailable</c> and never an empty set, so the decision is CAN'T
///              VERIFY; a failed revalidation keeps answering the copy in memory, because the zones and the rules that decide FREE always come
///              from a fresh answer of their own. Nothing is written to disk.
/// </summary>
internal sealed partial class ApiReferenceData : IReferenceData, IReferenceDataPrimer, IDisposable
{
	#region Constants
	/// <summary>
	/// The name of the HTTP client that carries the sign-in.
	/// </summary>
	public const string ClientName = "reference-data";

	/// <summary>
	/// The route of the reference data.
	/// </summary>
	private const string Route = "api/v1/reference-data";
	#endregion

	#region Static Instances
	/// <summary>
	/// How long the copy in memory is served before the server is asked again with its entity tag.
	/// </summary>
	public static readonly TimeSpan RevalidateAfter = TimeSpan.FromHours(1);

	/// <summary>
	/// How long the copy is served without a new request after a revalidation failed, so that calls made offline do not each wait for a timeout.
	/// </summary>
	public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(1);
	#endregion

	#region Fields
	/// <summary>
	/// Lets one request at a time ask the server.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// Creates the HTTP client.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// The clock that decides when to revalidate.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ApiReferenceData> logger;

	/// <summary>
	/// The set in memory, or <see langword="null"/> before the first answer.
	/// </summary>
	private ReferenceDataSet? cached;

	/// <summary>
	/// The entity tag of <see cref="cached"/>.
	/// </summary>
	private EntityTagHeaderValue? tag;

	/// <summary>
	/// The moment the server last confirmed <see cref="cached"/>.
	/// </summary>
	private DateTimeOffset confirmedAt;

	/// <summary>
	/// The moment before which a failed revalidation is not tried again.
	/// </summary>
	private DateTimeOffset retryAt;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiReferenceData"/> class.
	/// </summary>
	/// <param name="clients">Creates the HTTP client of the API.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ApiReferenceData(IHttpClientFactory clients, TimeProvider clock, ILogger<ApiReferenceData> logger)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.clients = clients;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs an answer that the phone cannot use.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="status">The HTTP status, or 0 when there was none.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The reference data could not be loaded (HTTP {Status})")]
	private static partial void LogUnavailable(ILogger logger, int status);

	/// <summary>
	/// Logs a call that failed before an answer came.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What failed.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The reference data call failed")]
	private static partial void LogCallFailed(ILogger logger, Exception exception);
	#endregion

	#region IReferenceData Implementation
	/// <inheritdoc />
	public async Task<Result<ReferenceDataSet>> GetReferenceDataAsync(CancellationToken cancellationToken = default)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (cached is not null && (clock.GetUtcNow() - confirmedAt < RevalidateAfter || clock.GetUtcNow() < retryAt))
			{
				return Result.Success(cached);
			}

			var asked = await AskAsync(cancellationToken).ConfigureAwait(false);
			if (asked.IsSuccess)
			{
				return Result.Success(asked.Value);
			}

			// A copy in memory that the server could not confirm is still the last published truth of data that changes a few times a year.
			if (cached is null)
			{
				return asked;
			}

			retryAt = clock.GetUtcNow() + RetryAfterFailure;
			return Result.Success(cached);
		}
		finally
		{
			_ = gate.Release();
		}
	}
	#endregion

	#region IReferenceDataPrimer Implementation
	/// <inheritdoc />
	public Result Prime(string responseJson)
	{
		ArgumentException.ThrowIfNullOrEmpty(responseJson);
		try
		{
			var body = JsonSerializer.Deserialize(responseJson, ReferenceDataJsonContext.Default.ReferenceDataResponse);
			if (body is null)
			{
				return Result.Failure(AccountErrors.ReferenceDataUnavailable());
			}

			var set = ReferenceDataMapper.ToDataSet(body);

			// Blocking is safe here: only the test hook of the emulator build calls this, once, from a thread that holds no other lock, and the
			// lock is held for the length of three assignments. No release path reaches it (TestHookService is registered under TEST_HOOKS only).
			gate.Wait();
			try
			{
				cached = set;
				tag = null;
				confirmedAt = DateTimeOffset.MaxValue;
				retryAt = DateTimeOffset.MinValue;
			}
			finally
			{
				_ = gate.Release();
			}

			return Result.Success();
		}
		catch (Exception exception) when (exception is JsonException or FormatException or ArgumentException)
		{
			LogCallFailed(logger, exception);
			return Result.Failure(AccountErrors.ReferenceDataUnavailable());
		}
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
	/// Asks the server, with the entity tag of the copy when there is one, and updates the copy.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The set in force, or the failure.</returns>
	private async Task<Result<ReferenceDataSet>> AskAsync(CancellationToken cancellationToken)
	{
		try
		{
			using var http = clients.CreateClient(ClientName);
			using var request = new HttpRequestMessage(HttpMethod.Get, Route);
			if (cached is not null && tag is not null)
			{
				request.Headers.IfNoneMatch.Add(tag);
			}

			using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
			if (response.StatusCode == HttpStatusCode.NotModified && cached is not null)
			{
				confirmedAt = clock.GetUtcNow();
				return Result.Success(cached);
			}

			if (response.StatusCode != HttpStatusCode.OK)
			{
				LogUnavailable(logger, (int)response.StatusCode);
				return Result.Failure<ReferenceDataSet>(AccountErrors.ReferenceDataUnavailable());
			}

			var body = await response.Content.ReadFromJsonAsync(ReferenceDataJsonContext.Default.ReferenceDataResponse, cancellationToken).ConfigureAwait(false);
			if (body is null)
			{
				LogUnavailable(logger, (int)response.StatusCode);
				return Result.Failure<ReferenceDataSet>(AccountErrors.ReferenceDataUnavailable());
			}

			cached = ReferenceDataMapper.ToDataSet(body);
			tag = response.Headers.ETag;
			confirmedAt = clock.GetUtcNow();
			return Result.Success(cached);
		}
		catch (Exception exception) when (exception is HttpRequestException or JsonException or FormatException or ArgumentException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			LogCallFailed(logger, exception);
			return Result.Failure<ReferenceDataSet>(AccountErrors.ReferenceDataUnavailable());
		}
	}
	#endregion
}
