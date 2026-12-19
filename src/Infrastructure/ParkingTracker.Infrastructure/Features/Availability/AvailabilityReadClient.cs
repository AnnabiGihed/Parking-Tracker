using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Contracts.Features.Availability;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The phone's adapter for <c>GET /api/v1/availability?bbox=</c>. It keeps the last answer of a few boxes in memory only, serves
///              one again while its <c>max-age</c> (60 seconds) lasts, and otherwise asks with <c>If-None-Match</c>, so that a <c>304</c> costs
///              no data. A failed call is a failed result, never an empty answer.
/// </summary>
internal sealed class AvailabilityReadClient : IAvailabilityReadClient
{
	#region Constants
	/// <summary>
	/// Names the call in the failure messages.
	/// </summary>
	private const string What = "availability"; // not-user-text: names the call in a failure message for the log

	/// <summary>
	/// How many boxes are remembered before the memory is cleared, so that panning the map cannot make it grow.
	/// </summary>
	private const int MaximumRemembered = 8;
	#endregion

	#region Fields
	/// <summary>
	/// Creates the HTTP client, which adds the sign-in and the language of the app.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// The clock that measures the lifetime of an answer.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The last answer of each box, by its query; memory only.
	/// </summary>
	private readonly ConcurrentDictionary<string, Remembered> remembered = new(StringComparer.Ordinal);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityReadClient"/> class.
	/// </summary>
	/// <param name="clients">Creates the HTTP client, which adds the sign-in and the language of the app.</param>
	/// <param name="clock">The clock that measures the lifetime of an answer.</param>
	public AvailabilityReadClient(IHttpClientFactory clients, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(clock);
		this.clients = clients;
		this.clock = clock;
	}
	#endregion

	#region IAvailabilityReadClient Implementation
	/// <inheritdoc />
	public async Task<Result<AvailabilityRead>> ReadAsync(GeoBox box, CancellationToken cancellationToken = default)
	{
		var query = string.Create(CultureInfo.InvariantCulture, $"bbox={box.West:R},{box.South:R},{box.East:R},{box.North:R}");
		remembered.TryGetValue(query, out var known);
		if (known is not null && StillValid(known) is { } remaining)
		{
			return Result.Success(known.Answer with { Lifetime = remaining });
		}

		try
		{
			using var http = clients.CreateClient(AvailabilityEventClient.ClientName);
			using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/availability?{query}");
			if (known?.ETag is { } tag)
			{
				request.Headers.TryAddWithoutValidation("If-None-Match", tag); // not-user-text: an HTTP header name
			}

			using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
			return await ReadAnswerAsync(response, query, known, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Result.Failure<AvailabilityRead>(ParkingApiFailures.TimedOut(What));
		}
		catch (HttpRequestException)
		{
			return Result.Failure<AvailabilityRead>(ParkingApiFailures.Unreachable(What));
		}
		catch (System.Text.Json.JsonException)
		{
			return Result.Failure<AvailabilityRead>(ParkingApiFailures.BadResponse(What));
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Turns the response into the answer: a <c>304</c> renews what is remembered, a <c>200</c> replaces it.
	/// </summary>
	/// <param name="response">The response.</param>
	/// <param name="query">The query of the box.</param>
	/// <param name="known">What was remembered for the box, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Cancels the read of the body.</param>
	/// <returns>The answer, or the failure.</returns>
	private async Task<Result<AvailabilityRead>> ReadAnswerAsync(HttpResponseMessage response, string query, Remembered? known, CancellationToken cancellationToken)
	{
		var lifetime = LifetimeOf(response.Headers.CacheControl);
		if (response.StatusCode == HttpStatusCode.NotModified && known is not null)
		{
			Remember(query, known with { FetchedAt = clock.GetUtcNow(), Lifetime = lifetime });
			return Result.Success(known.Answer with { Lifetime = lifetime });
		}

		if (!response.IsSuccessStatusCode)
		{
			return Result.Failure<AvailabilityRead>(ParkingApiFailures.HttpStatus(What, (int)response.StatusCode));
		}

		var body = await response.Content.ReadFromJsonAsync(AvailabilityJsonContext.Default.AvailabilityResponse, cancellationToken).ConfigureAwait(false);
		if (body is null)
		{
			return Result.Failure<AvailabilityRead>(ParkingApiFailures.BadResponse(What));
		}

		var answer = new AvailabilityRead(body.AsOf, body.EnabledAreas ?? [], body.Available ?? [], lifetime);
		Remember(query, new Remembered(answer, response.Headers.ETag?.ToString(), clock.GetUtcNow(), lifetime));
		return Result.Success(answer);
	}

	/// <summary>
	/// Tells how long a remembered answer may still be served.
	/// </summary>
	/// <param name="known">The remembered answer.</param>
	/// <returns>The time left, or <see langword="null"/> when its lifetime ran out.</returns>
	private TimeSpan? StillValid(Remembered known)
	{
		var remaining = known.FetchedAt + known.Lifetime - clock.GetUtcNow();
		return remaining > TimeSpan.Zero ? remaining : null;
	}

	/// <summary>
	/// Remembers the answer of a box.
	/// </summary>
	/// <param name="query">The query of the box.</param>
	/// <param name="value">The answer with its tag and time.</param>
	private void Remember(string query, Remembered value)
	{
		if (remembered.Count >= MaximumRemembered && !remembered.ContainsKey(query))
		{
			remembered.Clear();
		}

		remembered[query] = value;
	}

	/// <summary>
	/// Reads the lifetime from the <c>Cache-Control</c> header.
	/// </summary>
	/// <param name="header">The header, or <see langword="null"/>.</param>
	/// <returns>The <c>max-age</c>, or the default of 60 seconds.</returns>
	private static TimeSpan LifetimeOf(CacheControlHeaderValue? header)
	{
		return header?.MaxAge is { } maxAge && maxAge > TimeSpan.Zero ? maxAge : AvailabilityRules.DefaultLifetime;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The last answer of one box, its entity tag and when it was fetched, kept in memory only.
	/// </summary>
	/// <param name="Answer">The answer.</param>
	/// <param name="ETag">The entity tag, or <see langword="null"/> when the server sent none.</param>
	/// <param name="FetchedAt">When the answer was fetched or last confirmed with a <c>304</c>.</param>
	/// <param name="Lifetime">How long the answer may be served without asking.</param>
	private sealed record Remembered(AvailabilityRead Answer, string? ETag, DateTimeOffset FetchedAt, TimeSpan Lifetime);
	#endregion
}
