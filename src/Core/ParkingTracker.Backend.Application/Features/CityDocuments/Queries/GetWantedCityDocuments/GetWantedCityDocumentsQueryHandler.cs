using ParkingTracker.Backend.Application.Features.CityDocuments.Abstractions;
using ParkingTracker.Backend.Application.Features.CityDocuments.Models;
using ParkingTracker.Backend.Application.Features.CityDocuments.Services;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CityDocuments.Queries.GetWantedCityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetWantedCityDocumentsQuery"/> (ADR-0053). The documents are wanted when the last failure of the City
///              documents check or of the City sectors rebuild came after their last verification and says the City's website could not
///              be read. Nothing is wanted while the last failure of the rebuild is a refusal by the parser or the guard, whatever the
///              documents check says: the same bytes would be refused again. The answer lists only the documents that have no valid
///              delivery yet, so a partial delivery resumes.
/// </summary>
public sealed class GetWantedCityDocumentsQueryHandler : IQueryHandler<GetWantedCityDocumentsQuery, IReadOnlyList<string>>
{
	#region Static Instances
	/// <summary>
	/// The failure codes that say the City's website could not be read: no answer, no connection or an error status, a refusal, and an
	/// answer that is not a PDF.
	/// </summary>
	private static readonly HashSet<string> SiteUnreadable = new(StringComparer.Ordinal)
	{
		$"{UpstreamService.City}.Timeout",
		$"{UpstreamService.City}.Unavailable",
		$"{UpstreamService.City}.Refused",
		$"{UpstreamService.City}.BadResponse",
	};
	#endregion

	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// The expected addresses.
	/// </summary>
	private readonly CityDocumentAddresses addresses;

	/// <summary>
	/// The documents waiting to be used.
	/// </summary>
	private readonly ICityDocumentUploads uploads;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetWantedCityDocumentsQueryHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="addresses">The expected addresses.</param>
	/// <param name="uploads">The documents waiting to be used.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetWantedCityDocumentsQueryHandler(ICoverageAreaRepository areas, CityDocumentAddresses addresses, ICityDocumentUploads uploads, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(addresses);
		ArgumentNullException.ThrowIfNull(uploads);
		ArgumentNullException.ThrowIfNull(clock);
		this.areas = areas;
		this.addresses = addresses;
		this.uploads = uploads;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	/// <remarks>The result is always a success; its value is empty when nothing is wanted.</remarks>
	public async Task<Result<IReadOnlyList<string>>> Handle(GetWantedCityDocumentsQuery request, CancellationToken cancellationToken)
	{
		var city = await areas.FindByCodeAsync(AreaCode.Create(CoverageArea.CityOfBrusselsCode).Value, cancellationToken).ConfigureAwait(false);
		var region = await areas.FindByCodeAsync(AreaCode.Region, cancellationToken).ConfigureAwait(false);
		var sectorFailure = OpenFailure(region, SourceKind.CitySectors);
		var refused = sectorFailure is not null && !SiteUnreadable.Contains(sectorFailure);
		var documentsFailure = OpenFailure(city, SourceKind.CityDocuments);
		var unreadable = sectorFailure is not null || (documentsFailure is not null && SiteUnreadable.Contains(documentsFailure));
		if (refused || !unreadable)
		{
			return Result.Success<IReadOnlyList<string>>([]);
		}

		var expected = await addresses.ReadAsync(cancellationToken).ConfigureAwait(false);
		var received = await uploads.ReadAddressesAsync(clock.GetUtcNow() - CityDocumentDelivery.Lifetime, cancellationToken).ConfigureAwait(false);
		return Result.Success<IReadOnlyList<string>>(expected.Except(received, StringComparer.Ordinal).ToList());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the failure that is the last thing that happened to a source.
	/// </summary>
	/// <param name="area">The area of the source, or <see langword="null"/> when it does not exist.</param>
	/// <param name="source">The source.</param>
	/// <returns>The code of a failure after the last verification, or <see langword="null"/>.</returns>
	private static string? OpenFailure(CoverageArea? area, SourceKind source)
	{
		var dataset = area?.Datasets.FirstOrDefault(candidate => candidate.Source == source);
		return dataset is { LastFailureCode: { } code, LastFailedAtUtc: { } failedAt } && failedAt > dataset.VerifiedAtUtc
			? code.Value
			: null;
	}
	#endregion
}
