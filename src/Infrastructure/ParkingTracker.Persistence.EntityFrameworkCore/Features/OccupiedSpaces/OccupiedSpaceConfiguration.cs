using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="OccupiedSpaceRow"/> to the table <c>occupied_spaces</c>, with an index for the reads by box and one for the
///              hourly clean-up. There is deliberately no foreign key: the table must not lead to an account (ADR-0054).
/// </summary>
internal sealed class OccupiedSpaceConfiguration : IEntityTypeConfiguration<OccupiedSpaceRow>
{
	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<OccupiedSpaceRow> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		_ = builder.ToTable("occupied_spaces");
		_ = builder.HasKey(row => row.ClaimId);
		_ = builder.Property(row => row.ClaimId).HasColumnName("claim_id").ValueGeneratedNever();
		_ = builder.Property(row => row.Position).HasColumnName("position").HasColumnType("geometry(Point,3857)").IsRequired();
		_ = builder.Property(row => row.ExpiresAtUtc).HasColumnName("expires_at").HasColumnType("timestamp with time zone"); // not-user-text: database column type, never shown
		_ = builder.HasIndex(row => row.Position).HasMethod("gist");
		_ = builder.HasIndex(row => row.ExpiresAtUtc);
	}
	#endregion
}
