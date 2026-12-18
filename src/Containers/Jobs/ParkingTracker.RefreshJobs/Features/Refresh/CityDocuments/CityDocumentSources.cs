using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;

namespace ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The official documents of the City of Brussels the check fingerprints: the distinct addresses of the sources of the
///              published City sectors, in address order (ADR-0043). The list is read from the database at every check, so a new
///              published version of the sectors changes the documents the check reads without a release of the jobs host. A
///              check that finds no published sectors, or sectors without a source, stops with an exception: it must never look at
///              nothing and report that all is well.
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
	/// Reads the distinct addresses of the documents from the published City sectors.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The addresses, ordered.</returns>
	/// <exception cref="InvalidOperationException">No City sectors are published, or they list no document.</exception>
	public async Task<IReadOnlyList<string>> ReadUrlsAsync(CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var reader = scope.ServiceProvider.GetRequiredService<IPublishedDataReader>();
			var sectors = await reader.ReadCitySectorsAsync(new DataQuery(AreaCode.Region), cancellationToken).ConfigureAwait(false);
			if (sectors.Sources.Count == 0)
			{
				throw new InvalidOperationException("The City sectors are not published, so the City documents to check are unknown.");
			}

			var urls = sectors.Rows
				.SelectMany(sector => sector.Sources)
				.Select(source => source.Url)
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal)
				.ToList();
			return urls.Count == 0 ? throw new InvalidOperationException("The published City sectors list no document.") : urls;
		}
	}
	#endregion
}
