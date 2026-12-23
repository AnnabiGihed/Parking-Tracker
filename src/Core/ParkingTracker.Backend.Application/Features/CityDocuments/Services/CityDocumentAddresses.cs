using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;

namespace ParkingTracker.Backend.Application.Features.CityDocuments.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The official documents of the City of Brussels the server expects: the distinct addresses of the sources of the
///              published City sectors and tolerance sectors, in address order (ADR-0043). The API uses them to judge a delivery
///              (ADR-0053) and the jobs host to check the documents, so the rule is written once. A list that cannot be built from both
///              sources is an error: nobody may look at nothing, or at a part, and report that all is well.
/// </summary>
public sealed class CityDocumentAddresses
{
	#region Fields
	/// <summary>
	/// Reads the published data.
	/// </summary>
	private readonly IPublishedDataReader reader;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentAddresses"/> class.
	/// </summary>
	/// <param name="reader">Reads the published data.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	public CityDocumentAddresses(IPublishedDataReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);
		this.reader = reader;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the distinct addresses of the documents from the published City sectors and tolerance sectors.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The addresses, ordered.</returns>
	/// <exception cref="InvalidOperationException">The City sectors or the tolerance sectors are not published, or they list no document.</exception>
	public async Task<IReadOnlyList<string>> ReadAsync(CancellationToken cancellationToken)
	{
		var query = new DataQuery(AreaCode.Region);
		var citySectors = await reader.ReadCitySectorsAsync(query, cancellationToken).ConfigureAwait(false);
		var toleranceSectors = await reader.ReadToleranceSectorsAsync(query, cancellationToken).ConfigureAwait(false);
		if (citySectors.Sources.Count == 0 || toleranceSectors.Sources.Count == 0)
		{
			throw new InvalidOperationException("The City sectors or the tolerance sectors are not published, so the City documents to check are unknown.");
		}

		var urls = citySectors.Rows
			.Concat(toleranceSectors.Rows)
			.SelectMany(sector => sector.Sources)
			.Select(source => source.Url)
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal)
			.ToList();
		return urls.Count == 0 ? throw new InvalidOperationException("The published City sectors and tolerance sectors list no document.") : urls;
	}
	#endregion
}
