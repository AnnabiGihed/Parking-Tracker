using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;

namespace ParkingTracker.RefreshJobs.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The City sectors as they are published now (ADR-0043), which the City sector builder takes as its starting point: the
///              sector list, the address of each document and everything a document does not hold (names, municipality, area, tolerance
///              agreements) come from the database, never from the code, so a new sector reaches the builder with a seed version only.
///              A builder that finds no published sectors stops with an exception: it must never rebuild from nothing.
/// </summary>
public sealed class PublishedCitySectors
{
	#region Fields
	/// <summary>
	/// Opens the scope that holds the reader of the published data.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedCitySectors"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens the scope that holds the reader of the published data.</param>
	/// <exception cref="ArgumentNullException"><paramref name="scopeFactory"/> is <see langword="null"/>.</exception>
	public PublishedCitySectors(IServiceScopeFactory scopeFactory)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		this.scopeFactory = scopeFactory;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the published City sectors.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The sectors, in publication order.</returns>
	/// <exception cref="InvalidOperationException">No City sectors are published.</exception>
	public async Task<IReadOnlyList<SectorDefinition>> ReadAsync(CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var reader = scope.ServiceProvider.GetRequiredService<IPublishedDataReader>();
			var sectors = await reader.ReadCitySectorsAsync(new DataQuery(AreaCode.Region), cancellationToken).ConfigureAwait(false);
			return sectors.Sources.Count == 0 || sectors.Rows.Count == 0
				? throw new InvalidOperationException("The City sectors are not published, so there is nothing to rebuild.")
				: sectors.Rows;
		}
	}
	#endregion
}
