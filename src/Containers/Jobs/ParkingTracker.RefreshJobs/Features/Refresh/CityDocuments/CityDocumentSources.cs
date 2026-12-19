using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;

namespace ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The official documents of the City of Brussels the check fingerprints: the distinct addresses of the sources of the
///              published City sectors and tolerance sectors, in address order (ADR-0043). The phone confirms every source of both
///              before it answers for a sector, so a document missing here stops the answers of that sector. The list is read from
///              the database at every check, so a new published version of the sectors changes the documents the check reads without
///              a release of the jobs host. A check that finds either source unpublished, or no document at all, stops with an
///              exception: it must never look at nothing, or at a part, and report that all is well.
/// </summary>
public sealed class CityDocumentSources
{
	#region Fields
	/// <summary>
	/// Opens the scope that holds the reader of the published data.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentSources"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens the scope that holds the reader of the published data.</param>
	/// <exception cref="ArgumentNullException"><paramref name="scopeFactory"/> is <see langword="null"/>.</exception>
	public CityDocumentSources(IServiceScopeFactory scopeFactory)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		this.scopeFactory = scopeFactory;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the distinct addresses of the documents from the published City sectors and tolerance sectors.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The addresses, ordered.</returns>
	/// <exception cref="InvalidOperationException">The City sectors or the tolerance sectors are not published, or they list no document.</exception>
	public async Task<IReadOnlyList<string>> ReadUrlsAsync(CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var reader = scope.ServiceProvider.GetRequiredService<IPublishedDataReader>();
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
	}
	#endregion
}
