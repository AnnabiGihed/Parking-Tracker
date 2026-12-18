using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Contracts.Features.ParkingData.Freshness;
using ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Infrastructure.Upstream.Features.PaidHours;
using ParkingTracker.Infrastructure.Upstream.Features.Zones;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.ParkingDataApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The phone's adapter for the parking data endpoints (architecture 5.5 and 5.7): it implements the source ports of the
///              decision engine over a typed HTTP client whose base address and bearer token come from the account API settings and the
///              <c>AuthenticatedHandler</c>, and maps every answer back to the domain value objects. Data that is not fresh is a
///              <c>ParkingApi.Stale</c> failure: a 503 with the problem type <c>parking-data-stale</c>, a freshness entry that is not
///              Fresh in a 200, or (5.7) an entry whose verification moment is older than the maximum age of its source by the phone's
///              own clock, so that a server or a copy that is itself behind cannot pass old data as fresh. Every other failure (network,
///              timeout, 401, 413, 429, 5xx, an unreadable body) is <c>ParkingApi.Unavailable</c>. Failures are results, never
///              exceptions, except a cancel by the caller.
///
///              City documents come from <c>official-lists/status</c>, read on every call and never kept, because the lists change
///              and the lifetime of this client is the host's choice. A document in the answer has the headers the server stored and
///              counts as a downloaded PDF, because the server only stores documents that were downloaded as a PDF (the check job must
///              keep that rule); a document that is not in the answer is a 404 for the headers and a failure for the download.
///
///              It is reached through the mode-switching clients of the ports, which pick it according to the data source mode of the
///              server; the maille options are always read from the upstream services until the port carries the municipality.
/// </summary>
internal sealed class ParkingDataApiClient : IParkingBrusselsClient, IAddressPointsClient, IParkingRulesClient, IMobilityLayersClient, ICityDocumentsClient
{
	#region Constants
	/// <summary>
	/// The name of the City documents in messages.
	/// </summary>
	public const string DocumentsWhat = "bruxelles.be";

	/// <summary>
	/// The name of the roadworks and events in messages.
	/// </summary>
	public const string WorksWhat = "roadworks and traffic events"; // not-user-text: failure message for the log, the app shows its own text for the error code

	/// <summary>
	/// The problem type of data that is not fresh.
	/// </summary>
	private const string StaleProblemType = "parking-data-stale";

	/// <summary>
	/// The status text of a dataset that is fresh.
	/// </summary>
	private const string FreshStatus = "Fresh";

	/// <summary>
	/// The route prefix of version 1.
	/// </summary>
	private const string Prefix = "api/v1/";
	#endregion

	#region Fields
	/// <summary>
	/// The HTTP client, with its base address and bearer token.
	/// </summary>
	private readonly HttpClient http;

	/// <summary>
	/// The configuration that holds the maximum age of each source.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The phone's clock, which the age of the data is measured against.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The code of the municipality whose maille options are listed, or <see langword="null"/> for none.
	/// </summary>
	private readonly string? municipality;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataApiClient"/> class for the dependency container.
	/// </summary>
	/// <param name="http">The HTTP client, whose base address and bearer token the host has set.</param>
	/// <param name="config">The configuration that holds the maximum age of each source.</param>
	/// <param name="clock">The phone's clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	[ActivatorUtilitiesConstructor]
	public ParkingDataApiClient(HttpClient http, IClientConfigProvider config, TimeProvider clock)
		: this(http, config, clock, municipality: null)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataApiClient"/> class.
	/// </summary>
	/// <param name="http">The HTTP client, whose base address and bearer token the caller has set.</param>
	/// <param name="config">The configuration that holds the maximum age of each source.</param>
	/// <param name="clock">The phone's clock.</param>
	/// <param name="municipality">The code of the municipality the maille options are asked for (the endpoint needs one, the port gives none), or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">An argument other than <paramref name="municipality"/> is <see langword="null"/>.</exception>
	public ParkingDataApiClient(HttpClient http, IClientConfigProvider config, TimeProvider clock, string? municipality)
	{
		ArgumentNullException.ThrowIfNull(http);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(clock);
		this.http = http;
		this.config = config;
		this.clock = clock;
		this.municipality = municipality;
	}
	#endregion

	#region IParkingBrusselsClient Implementation
	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ZoneSurface>>> GetZonesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return GetAsync(Route("zones", Box(box)), ZoneSurfaceParser.What, ParkingDataApiJsonContext.Default.ZonesResponse, answer => answer.Freshness, answer => All(answer.Zones, ParkingDataApiMapper.ToDomain), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ReservedSpace>>> GetSpacesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return GetAsync(Route("reserved-spaces", Box(box)), ReservedSpaceParser.What, ParkingDataApiJsonContext.Default.ReservedSpacesResponse, answer => answer.Freshness, answer => All(answer.Spaces, ParkingDataApiMapper.ToDomain), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<SectorMaille>>> GetMaillesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return GetAsync(Route("mailles", Box(box)), SectorMailleParser.What, ParkingDataApiJsonContext.Default.MaillesResponse, answer => answer.Freshness, answer => All(answer.Mailles, ParkingDataApiMapper.ToDomain), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<MailleOption>>> GetMailleOptionsAsync(CancellationToken cancellationToken)
	{
		var query = municipality is null ? string.Empty : $"municipality={Uri.EscapeDataString(municipality)}";
		return GetAsync(Route("mailles/options", query), MailleOptionParser.What, ParkingDataApiJsonContext.Default.MailleOptionsResponse, answer => answer.Freshness, answer => All(answer.Options, ParkingDataApiMapper.ToDomain), cancellationToken);
	}
	#endregion

	#region IAddressPointsClient Implementation
	/// <inheritdoc />
	public Task<Result<IReadOnlyList<AddressPoint>>> GetAddressPointsAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return GetAsync(Route("address-points", Box(box)), AddressPointParser.What, ParkingDataApiJsonContext.Default.AddressPointsResponse, answer => answer.Freshness, answer => All(answer.AddressPoints, ParkingDataApiMapper.ToDomain), cancellationToken);
	}
	#endregion

	#region IParkingRulesClient Implementation
	/// <inheritdoc />
	public Task<Result<IReadOnlyDictionary<string, ParkingRule>>> GetRulesAsync(string? code, DateTimeOffset now, CancellationToken cancellationToken)
	{
		var query = (string.IsNullOrEmpty(code) ? string.Empty : $"code={Uri.EscapeDataString(code)}&") + At(now);
		return GetAsync(
			Route("parking-rules", query),
			ParkingRuleParser.What,
			ParkingDataApiJsonContext.Default.ParkingRulesResponse,
			answer => answer.Freshness,
			answer => (IReadOnlyDictionary<string, ParkingRule>)answer.Rules.ToDictionary(rule => rule.Code, rule => ParkingDataApiMapper.ToDomain(rule), StringComparer.Ordinal),
			cancellationToken);
	}
	#endregion

	#region IMobilityLayersClient Implementation
	/// <inheritdoc />
	public Task<Result<IReadOnlyList<WorkItem>>> GetWorksAsync(GeoBox box, DateTimeOffset now, CancellationToken cancellationToken)
	{
		return GetAsync(Route("works", $"{Box(box)}&{At(now)}"), WorksWhat, ParkingDataApiJsonContext.Default.WorksResponse, answer => answer.Freshness, answer => All(answer.Works, ParkingDataApiMapper.ToDomain), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<CarPark>>> GetCarParksAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return GetAsync(Route("car-parks", Box(box)), CarParkParser.What, ParkingDataApiJsonContext.Default.CarParksResponse, answer => answer.Freshness, answer => All(answer.CarParks, ParkingDataApiMapper.ToDomain), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ChargingPoint>>> GetChargersAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return GetAsync(Route("charging-points", Box(box)), ChargingPointParser.What, ParkingDataApiJsonContext.Default.ChargingPointsResponse, answer => answer.Freshness, answer => All(answer.ChargingPoints, ParkingDataApiMapper.ToDomain), cancellationToken);
	}
	#endregion

	#region ICityDocumentsClient Implementation
	/// <inheritdoc />
	public async Task<Result<DocumentHeaders>> GetHeadersAsync(string url, CancellationToken cancellationToken)
	{
		var listed = await GetDocumentsAsync(cancellationToken).ConfigureAwait(false);
		if (listed.IsFailure)
		{
			return Result.Failure<DocumentHeaders>(listed.Error);
		}

		var document = Find(listed.Value, url);
		return Result.Success(document is null
			? new DocumentHeaders((int)HttpStatusCode.NotFound, null, null)
			: new DocumentHeaders((int)HttpStatusCode.OK, document.ETag, document.LastModified));
	}

	/// <inheritdoc />
	public async Task<Result<DownloadedDocument>> DownloadAsync(string url, CancellationToken cancellationToken)
	{
		var listed = await GetDocumentsAsync(cancellationToken).ConfigureAwait(false);
		if (listed.IsFailure)
		{
			return Result.Failure<DownloadedDocument>(listed.Error);
		}

		var document = Find(listed.Value, url);
		return document is null
			? Result.Failure<DownloadedDocument>(ParkingApiFailures.NotStored(DocumentsWhat))
			: Result.Success(new DownloadedDocument(true, document.Sha256));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the route of an endpoint with its query.
	/// </summary>
	/// <param name="endpoint">The endpoint path below the version.</param>
	/// <param name="query">The query without the question mark; empty for none.</param>
	/// <returns>The relative address.</returns>
	private static string Route(string endpoint, string query) => query.Length == 0 ? Prefix + endpoint : $"{Prefix}{endpoint}?{query}";

	/// <summary>
	/// Formats a box as the <c>bbox</c> query: minLon,minLat,maxLon,maxLat in EPSG:4326, at the precision the box has.
	/// </summary>
	/// <param name="box">The box.</param>
	/// <returns>The query part.</returns>
	private static string Box(GeoBox box)
	{
		return string.Create(CultureInfo.InvariantCulture, $"bbox={box.West:R},{box.South:R},{box.East:R},{box.North:R}");
	}

	/// <summary>
	/// Formats a moment as the <c>at</c> query: ISO 8601 with its offset, escaped.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <returns>The query part.</returns>
	private static string At(DateTimeOffset moment)
	{
		return "at=" + Uri.EscapeDataString(moment.ToString("O", CultureInfo.InvariantCulture));
	}

	/// <summary>
	/// Maps every row of an answer, keeping its order.
	/// </summary>
	/// <typeparam name="TIn">The transport record.</typeparam>
	/// <typeparam name="TOut">The domain value.</typeparam>
	/// <param name="rows">The rows of the answer.</param>
	/// <param name="map">Maps one row.</param>
	/// <returns>The mapped rows.</returns>
	private static IReadOnlyList<TOut> All<TIn, TOut>(IEnumerable<TIn> rows, Func<TIn, TOut> map) => [.. rows.Select(map)];

	/// <summary>
	/// Finds a document of the answer by its address.
	/// </summary>
	/// <param name="listed">The documents of the answer.</param>
	/// <param name="url">The address.</param>
	/// <returns>The document, or <see langword="null"/> when the server has none for the address.</returns>
	private static OfficialDocumentResponse? Find(IReadOnlyList<OfficialDocumentResponse> listed, string url)
	{
		return listed.FirstOrDefault(document => string.Equals(document.Url, url, StringComparison.Ordinal));
	}

	/// <summary>
	/// Reads the official documents.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The documents, or the failure of the request.</returns>
	private Task<Result<IReadOnlyList<OfficialDocumentResponse>>> GetDocumentsAsync(CancellationToken cancellationToken)
	{
		return GetAsync(
			Route("official-lists/status", string.Empty),
			DocumentsWhat,
			ParkingDataApiJsonContext.Default.OfficialListsStatusResponse,
			answer => answer.Freshness,
			answer => answer.Documents,
			cancellationToken);
	}

	/// <summary>
	/// Sends a GET and turns the answer into a result, with the failure rules of the class.
	/// </summary>
	/// <typeparam name="TAnswer">The transport record of the answer.</typeparam>
	/// <typeparam name="TValue">The mapped value.</typeparam>
	/// <param name="route">The relative address.</param>
	/// <param name="what">The name of the data in messages.</param>
	/// <param name="typeInfo">The JSON metadata of the answer.</param>
	/// <param name="freshnessOf">Reads the freshness entries of the answer.</param>
	/// <param name="map">Maps the answer to the value.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The value, or a <c>ParkingApi.Stale</c> or <c>ParkingApi.Unavailable</c> failure.</returns>
	private async Task<Result<TValue>> GetAsync<TAnswer, TValue>(
		string route,
		string what,
		JsonTypeInfo<TAnswer> typeInfo,
		Func<TAnswer, IReadOnlyList<FreshnessEntryResponse>> freshnessOf,
		Func<TAnswer, TValue> map,
		CancellationToken cancellationToken)
		where TAnswer : class
	{
		try
		{
			using var response = await http.GetAsync(new Uri(route, UriKind.Relative), cancellationToken).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode)
			{
				return Result.Failure<TValue>(await FailureOfAsync(response, what, cancellationToken).ConfigureAwait(false));
			}

			var answer = await response.Content.ReadFromJsonAsync(typeInfo, cancellationToken).ConfigureAwait(false);
			if (answer is null)
			{
				return Result.Failure<TValue>(ParkingApiFailures.BadResponse(what));
			}

			// The server always names the datasets it used, so an empty list is an answer that cannot be trusted as fresh.
			var freshness = freshnessOf(answer);
			return freshness.Count == 0 || freshness.Any(entry => !IsFresh(entry))
				? Result.Failure<TValue>(ParkingApiFailures.Stale(what))
				: Result.Success(map(answer));
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// Only the limit of the HTTP client fired, not the caller: a slow server, not a cancelled check.
			return Result.Failure<TValue>(ParkingApiFailures.TimedOut(what));
		}
		catch (HttpRequestException)
		{
			return Result.Failure<TValue>(ParkingApiFailures.Unreachable(what));
		}
#pragma warning disable CA1031 // Any fault of reading or mapping an answer is an unreadable answer, never an exception; a cancel by the caller is excluded.
		catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
		{
			return Result.Failure<TValue>(ParkingApiFailures.BadResponse(what));
		}
	}

	/// <summary>
	/// Tells whether a dataset of an answer counts as fresh: the server says Fresh and, by the phone's own clock, its verification moment
	/// is no older than the maximum age of its source (5.7). A source missing from the configuration in force takes the age of the
	/// built-in default. A source that neither knows (one a newer server adds) has no age here, so only the server's word counts for it.
	/// </summary>
	/// <param name="entry">The freshness entry of the dataset.</param>
	/// <returns><see langword="true"/> when the data may be used.</returns>
	private bool IsFresh(FreshnessEntryResponse entry)
	{
		if (!string.Equals(entry.Status, FreshStatus, StringComparison.Ordinal) || entry.VerifiedAt is not { } verifiedAt)
		{
			return false;
		}

		if (!config.Current.MaximumAges.TryGetValue(entry.Source, out var maximumAge)
			&& !ClientConfigSnapshot.Default.MaximumAges.TryGetValue(entry.Source, out maximumAge))
		{
			return true;
		}

		return clock.GetUtcNow() - verifiedAt <= maximumAge;
	}

	/// <summary>
	/// Maps an error status: 503 with the stale problem type is stale data, anything else is unavailable.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <param name="what">The name of the data in messages.</param>
	/// <param name="cancellationToken">Cancels the read of the problem.</param>
	/// <returns>The failure.</returns>
	private static async Task<Error> FailureOfAsync(HttpResponseMessage response, string what, CancellationToken cancellationToken)
	{
		if (response.StatusCode != HttpStatusCode.ServiceUnavailable)
		{
			return ParkingApiFailures.HttpStatus(what, (int)response.StatusCode);
		}

		try
		{
			using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
			var type = problem.RootElement.ValueKind == JsonValueKind.Object && problem.RootElement.TryGetProperty("type", out var value) ? value.GetString() : null;
			return string.Equals(type, StaleProblemType, StringComparison.Ordinal) ? ParkingApiFailures.Stale(what) : ParkingApiFailures.HttpStatus(what, (int)response.StatusCode);
		}
		catch (JsonException)
		{
			return ParkingApiFailures.HttpStatus(what, (int)response.StatusCode);
		}
	}
	#endregion
}
