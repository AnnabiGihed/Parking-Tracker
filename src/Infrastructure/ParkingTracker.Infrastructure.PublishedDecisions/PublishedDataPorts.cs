using System.Globalization;
using System.Net;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetAddressPoints;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetCarParks;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetChargingPoints;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailleOptions;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailles;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetOfficialDocuments;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetParkingRules;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReservedSpaces;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetWorks;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetZones;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.PublishedDecisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The five source ports of the phone's engine, answered from the published data by sending the server's own queries in
///              process, the answer the API would give without the HTTP hop. A result that is out of date, or a source that is not
///              published, becomes the stale failure of the API client (<c>ParkingApi.Stale</c>, "{what} out of date"); any other failure
///              becomes the unavailable one. It also keeps the oldest verification time of the data it served.
/// </summary>
public sealed class PublishedDataPorts : IParkingBrusselsClient, IAddressPointsClient, IParkingRulesClient, IMobilityLayersClient, ICityDocumentsClient
{
	#region Constants
	/// <summary>
	/// The code of a failure that says the data is out of date.
	/// </summary>
	public const string StaleCode = "ParkingApi.Stale";

	/// <summary>
	/// The code of any other failure.
	/// </summary>
	public const string UnavailableCode = "ParkingApi.Unavailable";

	/// <summary>
	/// The name of the roadworks source in a failure message.
	/// </summary>
	public const string WorksWhat = "roadworks and traffic events"; // not-user-text: failure message for the log, never shown

	/// <summary>
	/// The name of the City documents source in a failure message.
	/// </summary>
	public const string DocumentsWhat = "bruxelles.be";

	/// <summary>
	/// The name of the zone source in a failure message.
	/// </summary>
	public const string ZonesWhat = "parking.brussels";

	/// <summary>
	/// The name of the reserved space source in a failure message.
	/// </summary>
	public const string SpacesWhat = "parking.brussels spaces"; // not-user-text: failure message for the log, never shown

	/// <summary>
	/// The name of the sector zone source in a failure message.
	/// </summary>
	public const string MaillesWhat = "parking.brussels sectors"; // not-user-text: failure message for the log, never shown

	/// <summary>
	/// The name of the sector list source in a failure message.
	/// </summary>
	public const string MailleOptionsWhat = "parking.brussels sector list"; // not-user-text: failure message for the log, never shown

	/// <summary>
	/// The name of the address source in a failure message.
	/// </summary>
	public const string AddressWhat = "UrbIS";

	/// <summary>
	/// The name of the paid hours source in a failure message.
	/// </summary>
	public const string RulesWhat = "parking rules"; // not-user-text: failure message for the log, never shown

	/// <summary>
	/// The name of the car park source in a failure message.
	/// </summary>
	public const string CarParksWhat = "car parks"; // not-user-text: failure message for the log, never shown

	/// <summary>
	/// The name of the charging point source in a failure message.
	/// </summary>
	public const string ChargersWhat = "charging points"; // not-user-text: failure message for the log, never shown
	#endregion

	#region Fields
	/// <summary>
	/// Sends the queries.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The oldest verification time of the data served.
	/// </summary>
	private DateTime? oldestVerifiedAtUtc;

	/// <summary>
	/// The sources that gave no usable rows.
	/// </summary>
	private readonly HashSet<string> failedSources = new(StringComparer.Ordinal);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedDataPorts"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries.</param>
	/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
	public PublishedDataPorts(ISender sender)
	{
		ArgumentNullException.ThrowIfNull(sender);
		this.sender = sender;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the oldest verification time of the data served so far, or <see langword="null"/> when none was.
	/// </summary>
	public DateTime? OldestVerifiedAtUtc => oldestVerifiedAtUtc;

	/// <summary>
	/// Gets the sources that gave no usable rows, because they are missing or out of date, by their <c>What</c> constant.
	/// </summary>
	public IReadOnlyCollection<string> FailedSources => failedSources;
	#endregion

	#region IParkingBrusselsClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<ZoneSurface>>> GetZonesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Rows(await sender.Send(new GetZonesQuery(Box(box)), cancellationToken).ConfigureAwait(false), ZonesWhat);
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<ReservedSpace>>> GetSpacesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Rows(await sender.Send(new GetReservedSpacesQuery(Box(box)), cancellationToken).ConfigureAwait(false), SpacesWhat);
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<SectorMaille>>> GetMaillesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Rows(await sender.Send(new GetMaillesQuery(Box(box)), cancellationToken).ConfigureAwait(false), MaillesWhat);
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<MailleOption>>> GetMailleOptionsAsync(CancellationToken cancellationToken)
	{
		return Rows(await sender.Send(new GetMailleOptionsQuery(null), cancellationToken).ConfigureAwait(false), MailleOptionsWhat);
	}
	#endregion

	#region IAddressPointsClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<AddressPoint>>> GetAddressPointsAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Rows(await sender.Send(new GetAddressPointsQuery(Box(box)), cancellationToken).ConfigureAwait(false), AddressWhat);
	}
	#endregion

	#region IParkingRulesClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyDictionary<string, ParkingRule>>> GetRulesAsync(string? code, DateTimeOffset now, CancellationToken cancellationToken)
	{
		var result = await sender.Send(new GetParkingRulesQuery(string.IsNullOrEmpty(code) ? null : code, At(now)), cancellationToken).ConfigureAwait(false);
		var rows = Rows(result, RulesWhat);
		return rows.IsFailure
			? Result.Failure<IReadOnlyDictionary<string, ParkingRule>>(rows.Error)
			: Result.Success<IReadOnlyDictionary<string, ParkingRule>>(rows.Value.ToDictionary(row => row.Code, row => row.Rule, StringComparer.Ordinal));
	}
	#endregion

	#region IMobilityLayersClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<WorkItem>>> GetWorksAsync(GeoBox box, DateTimeOffset now, CancellationToken cancellationToken)
	{
		return Rows(await sender.Send(new GetWorksQuery(Box(box), At(now)), cancellationToken).ConfigureAwait(false), WorksWhat);
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<CarPark>>> GetCarParksAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Rows(await sender.Send(new GetCarParksQuery(Box(box)), cancellationToken).ConfigureAwait(false), CarParksWhat);
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<ChargingPoint>>> GetChargersAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Rows(await sender.Send(new GetChargingPointsQuery(Box(box)), cancellationToken).ConfigureAwait(false), ChargersWhat);
	}
	#endregion

	#region ICityDocumentsClient Implementation
	/// <inheritdoc />
	public async Task<Result<DocumentHeaders>> GetHeadersAsync(string url, CancellationToken cancellationToken)
	{
		var listed = Rows(await sender.Send(new GetOfficialDocumentsQuery(), cancellationToken).ConfigureAwait(false), DocumentsWhat);
		if (listed.IsFailure)
		{
			return Result.Failure<DocumentHeaders>(listed.Error);
		}

		var document = listed.Value.FirstOrDefault(found => string.Equals(found.Url, url, StringComparison.Ordinal));
		return Result.Success(document is null
			? new DocumentHeaders((int)HttpStatusCode.NotFound, null, null)
			: new DocumentHeaders((int)HttpStatusCode.OK, document.ETag, document.LastModified));
	}

	/// <inheritdoc />
	public async Task<Result<DownloadedDocument>> DownloadAsync(string url, CancellationToken cancellationToken)
	{
		var listed = Rows(await sender.Send(new GetOfficialDocumentsQuery(), cancellationToken).ConfigureAwait(false), DocumentsWhat);
		if (listed.IsFailure)
		{
			return Result.Failure<DownloadedDocument>(listed.Error);
		}

		var document = listed.Value.FirstOrDefault(found => string.Equals(found.Url, url, StringComparison.Ordinal));
		return document is null
			? Result.Failure<DownloadedDocument>(new Error(UnavailableCode, $"{DocumentsWhat} document not stored"))
			: Result.Success(new DownloadedDocument(true, document.Sha256));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes a box the way the query takes it.
	/// </summary>
	/// <param name="box">The box.</param>
	/// <returns>The text <c>west,south,east,north</c>.</returns>
	private static string Box(GeoBox box)
	{
		return string.Create(CultureInfo.InvariantCulture, $"{box.West:R},{box.South:R},{box.East:R},{box.North:R}");
	}

	/// <summary>
	/// Writes a moment the way the query takes it.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <returns>The ISO 8601 text.</returns>
	private static string At(DateTimeOffset moment) => moment.ToString("O", CultureInfo.InvariantCulture);

	/// <summary>
	/// Turns the result of a query into the result of a port, and notes the verification times of the data it served.
	/// </summary>
	/// <typeparam name="TRow">The type of a row.</typeparam>
	/// <param name="result">The result of the query.</param>
	/// <param name="what">The name of the source, for the failure message.</param>
	/// <returns>The rows, or the stale or unavailable failure.</returns>
	private Result<IReadOnlyList<TRow>> Rows<TRow>(Result<DataAnswer<TRow>> result, string what)
	{
		if (result.IsFailure)
		{
			_ = failedSources.Add(what);
			var code = string.Equals(result.Error.Code, PublishedDataErrors.StaleCode, StringComparison.Ordinal) ? StaleCode : UnavailableCode;
			var message = string.Equals(code, StaleCode, StringComparison.Ordinal) ? $"{what} out of date" : $"{what} unavailable"; // not-user-text: failure message for the log, never shown
			return Result.Failure<IReadOnlyList<TRow>>(new Error(code, message));
		}

		var answer = result.Value;
		if (answer.Freshness.Count == 0 || answer.Freshness.Any(entry => entry.Status != FreshnessStatus.Fresh))
		{
			_ = failedSources.Add(what);
			return Result.Failure<IReadOnlyList<TRow>>(new Error(StaleCode, $"{what} out of date"));
		}

		foreach (var verified in answer.Freshness.Where(entry => entry.VerifiedAtUtc is not null).Select(entry => entry.VerifiedAtUtc!.Value))
		{
			oldestVerifiedAtUtc = oldestVerifiedAtUtc is null || verified < oldestVerifiedAtUtc ? verified : oldestVerifiedAtUtc;
		}

		return Result.Success(answer.Rows);
	}
	#endregion
}
