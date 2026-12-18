using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.OfficialDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="OfficialDocumentRow"/> to <c>official_documents</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/>.
/// </summary>
internal sealed class OfficialDocumentConfiguration : SnapshotRowConfiguration<OfficialDocumentRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "official_documents";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<OfficialDocumentRow> builder)
	{
		_ = builder.Property(row => row.Url).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.ETag).HasColumnType("text");
		_ = builder.Property(row => row.LastModified).HasColumnType("text");
		_ = builder.Property(row => row.Sha256).HasColumnType("text").IsRequired();
	}
	#endregion
}
