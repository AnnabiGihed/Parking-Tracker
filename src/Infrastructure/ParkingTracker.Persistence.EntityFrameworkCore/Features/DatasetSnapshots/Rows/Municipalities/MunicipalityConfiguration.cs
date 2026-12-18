using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Municipalities;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="MunicipalityRow"/> to <c>reference_municipalities</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/>.
/// </summary>
internal sealed class MunicipalityConfiguration : SnapshotRowConfiguration<MunicipalityRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "reference_municipalities";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<MunicipalityRow> builder)
	{
		_ = builder.Property(row => row.MunicipalityId).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Name).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.NameNl).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Mu).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Kind).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Prefixes).HasColumnType("jsonb").IsRequired();
		_ = builder.Property(row => row.Lims).HasColumnType("jsonb").IsRequired();
		_ = builder.Property(row => row.NoteKey).HasColumnType("text");
	}
	#endregion
}
