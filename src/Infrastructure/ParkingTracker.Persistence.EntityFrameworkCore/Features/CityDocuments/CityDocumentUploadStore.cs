using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.CityDocuments.Abstractions;
using ParkingTracker.Backend.Application.Features.CityDocuments.Models;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The delivered City documents on PostgreSQL (ADR-0053). A save is tracked for the unit of work, so the document and the
///              request for the rebuild commit together; a delete is one statement that takes effect at once.
/// </summary>
internal sealed class CityDocumentUploadStore : ICityDocumentUploads
{
	#region Fields
	/// <summary>
	/// The server database context.
	/// </summary>
	private readonly DbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentUploadStore"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public CityDocumentUploadStore(DbContext dbContext)
	{
		this.dbContext = dbContext;
	}
	#endregion

	#region ICityDocumentUploads Implementation
	/// <inheritdoc />
	public async Task<IReadOnlyList<string>> ReadAddressesAsync(DateTimeOffset moment, CancellationToken cancellationToken = default)
	{
		return await ReceivedAfter(moment).Select(row => row.Url).ToListAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<CityDocumentUpload>> ReadAsync(DateTimeOffset moment, CancellationToken cancellationToken = default)
	{
		return await ReceivedAfter(moment)
			.Select(row => new CityDocumentUpload(row.Url, row.Content, row.ETag, row.LastModified, row.Sha256, row.ReceivedAtUtc))
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task SaveAsync(CityDocumentUpload upload, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(upload);
		var rows = dbContext.Set<CityDocumentUploadRow>();
		var row = await rows.FindAsync([upload.Url], cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			_ = rows.Add(new CityDocumentUploadRow
			{
				Url = upload.Url,
				Content = upload.Content,
				ETag = upload.ETag,
				LastModified = upload.LastModified,
				Sha256 = upload.Sha256,
				ReceivedAtUtc = upload.ReceivedAtUtc.ToUniversalTime(),
			});
			return;
		}

		row.Content = upload.Content;
		row.ETag = upload.ETag;
		row.LastModified = upload.LastModified;
		row.Sha256 = upload.Sha256;
		row.ReceivedAtUtc = upload.ReceivedAtUtc.ToUniversalTime();
	}

	/// <inheritdoc />
	public async Task DeleteAsync(DateTimeOffset moment, CancellationToken cancellationToken = default)
	{
		var latest = moment.ToUniversalTime();
		_ = await dbContext.Set<CityDocumentUploadRow>()
			.Where(row => row.ReceivedAtUtc <= latest)
			.ExecuteDeleteAsync(cancellationToken)
			.ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts a read of the documents received after a moment.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <returns>The query.</returns>
	private IQueryable<CityDocumentUploadRow> ReceivedAfter(DateTimeOffset moment)
	{
		var earliest = moment.ToUniversalTime();
		return dbContext.Set<CityDocumentUploadRow>().AsNoTracking().Where(row => row.ReceivedAtUtc > earliest);
	}
	#endregion
}
