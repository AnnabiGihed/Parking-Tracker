using ParkingTracker.Backend.Application.Features.CityDocuments.Services;

namespace ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The official documents of the City of Brussels the check fingerprints, as <see cref="CityDocumentAddresses"/> lists
///              them. The phone confirms every source of both sector sets before it answers for a sector, so a document missing here
///              stops the answers of that sector. The list is read from the database at every check, so a new published version of the
///              sectors changes the documents the check reads without a release of the jobs host.
/// </summary>
public sealed class CityDocumentSources
{
	#region Fields
	/// <summary>
	/// Opens the scope that holds the reader of the addresses.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentSources"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens the scope that holds the reader of the addresses.</param>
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
			return await scope.ServiceProvider.GetRequiredService<CityDocumentAddresses>().ReadAsync(cancellationToken).ConfigureAwait(false);
		}
	}
	#endregion
}
