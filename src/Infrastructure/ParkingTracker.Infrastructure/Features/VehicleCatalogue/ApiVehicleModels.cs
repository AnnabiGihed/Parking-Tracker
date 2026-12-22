using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Makes;

namespace ParkingTracker.Infrastructure.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Serves <see cref="IVehicleModels"/> from <c>GET /api/v1/vehicle-catalogue/makes/{makeCode}/models</c> (ADR-0048). The models of
///              a make are held in memory for an hour, as the server lets the phone reuse them, and are not written to disk. The models
///              only suggest what the user may type, so nothing here fails the form: a make without a code, <c>other</c>, a refusal, a
///              timeout or an answer that cannot be read gives an empty list, or the copy in memory when one exists, and a failed call
///              is not repeated for a minute so that offline taps do not each wait for a timeout. Only a successful answer is kept,
///              and an empty list from the server is a successful answer.
/// </summary>
internal sealed partial class ApiVehicleModels : IVehicleModels
{
	#region Constants
	/// <summary>
	/// The name of the HTTP client that carries the sign-in.
	/// </summary>
	public const string ClientName = "vehicle-models";

	/// <summary>
	/// The start of the route of a make; the code and <see cref="RouteEnd"/> follow.
	/// </summary>
	private const string RouteStart = "api/v1/vehicle-catalogue/makes/";

	/// <summary>
	/// The end of the route of a make.
	/// </summary>
	private const string RouteEnd = "/models";
	#endregion

	#region Static Instances
	/// <summary>
	/// How long the models of a make are served from memory before the server is asked again.
	/// </summary>
	public static readonly TimeSpan KeepFor = TimeSpan.FromHours(1);

	/// <summary>
	/// How long a failed call is not repeated for the same make.
	/// </summary>
	public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(1);
	#endregion

	#region Fields
	/// <summary>
	/// The models read so far, by make code.
	/// </summary>
	private readonly ConcurrentDictionary<string, Kept> kept = new(StringComparer.Ordinal);

	/// <summary>
	/// The moment before which a failed make is not asked again, by make code.
	/// </summary>
	private readonly ConcurrentDictionary<string, DateTimeOffset> failedUntil = new(StringComparer.Ordinal);

	/// <summary>
	/// Creates the HTTP client.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// The clock that decides when a copy is old.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ApiVehicleModels> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiVehicleModels"/> class.
	/// </summary>
	/// <param name="clients">Creates the HTTP client of the API.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ApiVehicleModels(IHttpClientFactory clients, TimeProvider clock, ILogger<ApiVehicleModels> logger)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.clients = clients;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region IVehicleModels Implementation
	/// <inheritdoc />
	public async Task<IReadOnlyList<VehicleModelOption>> GetModelsAsync(string makeCode, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(makeCode) || string.Equals(makeCode, VehicleMakes.Other, StringComparison.Ordinal))
		{
			return [];
		}

		var now = clock.GetUtcNow();
		var copy = kept.GetValueOrDefault(makeCode);
		if (copy is not null && now - copy.At < KeepFor)
		{
			return copy.Models;
		}

		if (failedUntil.TryGetValue(makeCode, out var until) && now < until)
		{
			return copy?.Models ?? [];
		}

		var asked = await AskAsync(makeCode, cancellationToken).ConfigureAwait(false);
		if (asked is null)
		{
			failedUntil[makeCode] = clock.GetUtcNow() + RetryAfterFailure;
			return copy?.Models ?? [];
		}

		_ = failedUntil.TryRemove(makeCode, out _);
		kept[makeCode] = new Kept(asked, clock.GetUtcNow());
		return asked;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs an answer that the phone cannot use.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="status">The HTTP status.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "The car models could not be loaded (HTTP {Status})")]
	private static partial void LogUnavailable(ILogger logger, int status);

	/// <summary>
	/// Logs a call that failed before an answer came.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What failed.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "The car models call failed")]
	private static partial void LogCallFailed(ILogger logger, Exception exception);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Asks the server for the models of a make.
	/// </summary>
	/// <param name="makeCode">The code of the make.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The models, or <see langword="null"/> when no usable answer came.</returns>
	private async Task<IReadOnlyList<VehicleModelOption>?> AskAsync(string makeCode, CancellationToken cancellationToken)
	{
		try
		{
			using var http = clients.CreateClient(ClientName);
			using var response = await http.GetAsync(new Uri(RouteStart + Uri.EscapeDataString(makeCode) + RouteEnd, UriKind.Relative), cancellationToken).ConfigureAwait(false);
			if (response.StatusCode != HttpStatusCode.OK)
			{
				LogUnavailable(logger, (int)response.StatusCode);
				return null;
			}

			var body = await response.Content.ReadFromJsonAsync(VehicleModelsJsonContext.Default.VehicleModelsResponse, cancellationToken).ConfigureAwait(false);
			if (body?.Models is null)
			{
				LogUnavailable(logger, (int)response.StatusCode);
				return null;
			}

			return [.. body.Models.Where(model => !string.IsNullOrWhiteSpace(model.Name)).Select(model => new VehicleModelOption(model.Name, model.FirstYear, model.LastYear))];
		}
		catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException or UriFormatException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			LogCallFailed(logger, exception);
			return null;
		}
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The models of one make in memory and when they were read.
	/// </summary>
	/// <param name="Models">The models, the most registered first.</param>
	/// <param name="At">When they were read.</param>
	private sealed record Kept(IReadOnlyList<VehicleModelOption> Models, DateTimeOffset At);
	#endregion
}
