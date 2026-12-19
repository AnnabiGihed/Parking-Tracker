using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AvailabilityCountRow"/> to <c>availability_counts</c> (ADR-0045 section 5) with snake case column names: the
///              segment key and the bucket start as the composite primary key, and the two counters. The bucket start has an index of its
///              own for the window read and the hourly delete.
/// </summary>
internal sealed class AvailabilityCountConfiguration : IEntityTypeConfiguration<AvailabilityCountRow>
{
	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<AvailabilityCountRow> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.ToTable("availability_counts");
		builder.HasKey(row => new { row.SegmentKey, row.BucketStart });
		builder.Property(row => row.SegmentKey).HasColumnName("segment_key").HasColumnType("text").ValueGeneratedNever();
		builder.Property(row => row.BucketStart).HasColumnName("bucket_start").HasColumnType("timestamp with time zone").ValueGeneratedNever(); // not-user-text: SQL column type
		builder.Property(row => row.Parked).HasColumnName("parked");
		builder.Property(row => row.Left).HasColumnName("left");
		builder.HasIndex(row => row.BucketStart);
	}
	#endregion
}
