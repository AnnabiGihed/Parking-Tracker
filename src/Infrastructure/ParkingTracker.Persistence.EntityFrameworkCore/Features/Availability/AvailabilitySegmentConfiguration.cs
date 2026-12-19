using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AvailabilitySegmentRow"/> to <c>availability_segments</c> (ADR-0045 section 5) with snake case column names:
///              the key as primary key, the area and the street names as text, the shape as <c>geometry(MultiPolygon,3857)</c> with a GiST index,
///              the enabled flag, and the retirement day with an index that serves the 30-day delete.
/// </summary>
internal sealed class AvailabilitySegmentConfiguration : IEntityTypeConfiguration<AvailabilitySegmentRow>
{
	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<AvailabilitySegmentRow> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.ToTable("availability_segments");
		builder.HasKey(row => row.Key);
		builder.Property(row => row.Key).HasColumnName("segment_key").HasColumnType("text").ValueGeneratedNever();
		builder.Property(row => row.AreaCode).HasColumnName("area_code").HasColumnType("text").IsRequired();
		builder.Property(row => row.FrenchStreet).HasColumnName("french_street").HasColumnType("text").IsRequired();
		builder.Property(row => row.DutchStreet).HasColumnName("dutch_street").HasColumnType("text").IsRequired();
		builder.Property(row => row.Shape).HasColumnName("geometry").HasColumnType("geometry(MultiPolygon,3857)");
		builder.Property(row => row.Enabled).HasColumnName("enabled");
		builder.Property(row => row.RetiredOn).HasColumnName("retired_on").HasColumnType("date");
		builder.HasIndex(row => row.Shape).HasMethod("gist");
		builder.HasIndex(row => row.AreaCode);
		builder.HasIndex(row => row.RetiredOn);
	}
	#endregion
}
