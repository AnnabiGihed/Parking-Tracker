using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps the columns the two sector row tables share, on top of the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/>. The nested lists are <c>jsonb</c> documents: the database checks they
///              are valid JSON, and only the sector as a whole is ever read.
/// </summary>
/// <typeparam name="TRow">The row type of the table.</typeparam>
internal abstract class SectorRowConfiguration<TRow> : SnapshotRowConfiguration<TRow>
	where TRow : SectorRow
{
	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<TRow> builder)
	{
		_ = builder.Property(row => row.SectorId).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Name).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.NameNl).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Municipality).HasColumnType("text");
		_ = builder.Property(row => row.South).HasColumnType("numeric");
		_ = builder.Property(row => row.West).HasColumnType("numeric");
		_ = builder.Property(row => row.North).HasColumnType("numeric");
		_ = builder.Property(row => row.East).HasColumnType("numeric");
		_ = builder.Property(row => row.Sources).HasColumnType("jsonb").IsRequired();
		_ = builder.Property(row => row.Streets).HasColumnType("jsonb").IsRequired();
		_ = builder.Property(row => row.Tolerances).HasColumnType("jsonb").IsRequired();
	}
	#endregion
}
