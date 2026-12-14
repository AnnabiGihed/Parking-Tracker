using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Shadow;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="ShadowComparison"/> to <c>shadow.comparisons</c>, a table of its own schema so that the role of the
///              shadow host holds no right on the public schema beyond its reads, and an index on the run moment for the report.
/// </summary>
internal sealed class ShadowComparisonConfiguration : IEntityTypeConfiguration<ShadowComparison>
{
	#region Constants
	/// <summary>
	/// The schema of the shadow comparison.
	/// </summary>
	public const string SchemaName = "shadow";

	/// <summary>
	/// The name of the table.
	/// </summary>
	public const string TableName = "comparisons";
	#endregion

	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<ShadowComparison> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		_ = builder.ToTable(TableName, SchemaName);
		_ = builder.HasKey(row => row.Id);
		_ = builder.Property(row => row.Id).ValueGeneratedNever();
		_ = builder.Property(row => row.RunAtUtc).HasColumnType("timestamp with time zone"); // not-user-text: database column type, never shown
		_ = builder.Property(row => row.ServerVerifiedAtUtc).HasColumnType("timestamp with time zone"); // not-user-text: database column type, never shown
		_ = builder.Property(row => row.PointId).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Card).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Class).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.UpstreamVerdict).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.ServerVerdict).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.UpstreamDetail).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.ServerDetail).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.UpstreamNotes).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.ServerNotes).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.UpstreamZoneId).HasColumnType("text");
		_ = builder.Property(row => row.ServerZoneId).HasColumnType("text");
		_ = builder.Property(row => row.UpstreamTariff).HasColumnType("text");
		_ = builder.Property(row => row.ServerTariff).HasColumnType("text");
		_ = builder.HasIndex(row => row.RunAtUtc);
	}
	#endregion
}
