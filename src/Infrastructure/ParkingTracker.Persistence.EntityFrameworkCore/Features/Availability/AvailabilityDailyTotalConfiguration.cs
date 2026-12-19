using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AvailabilityDailyTotalRow"/> to <c>availability_daily_totals</c> (ADR-0045 section 3) with snake case column
///              names: the day as primary key and the three totals.
/// </summary>
internal sealed class AvailabilityDailyTotalConfiguration : IEntityTypeConfiguration<AvailabilityDailyTotalRow>
{
	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<AvailabilityDailyTotalRow> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.ToTable("availability_daily_totals");
		builder.HasKey(row => row.Day);
		builder.Property(row => row.Day).HasColumnName("day").HasColumnType("date").ValueGeneratedNever();
		builder.Property(row => row.EventsReceived).HasColumnName("events_received");
		builder.Property(row => row.EventsCounted).HasColumnName("events_counted");
		builder.Property(row => row.SegmentsPublished).HasColumnName("segments_published");
	}
	#endregion
}
