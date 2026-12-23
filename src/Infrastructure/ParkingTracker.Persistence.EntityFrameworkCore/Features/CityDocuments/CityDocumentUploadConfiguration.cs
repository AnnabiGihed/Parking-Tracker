using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="CityDocumentUploadRow"/> to the table <c>city_document_uploads</c>, one row per address.
/// </summary>
internal sealed class CityDocumentUploadConfiguration : IEntityTypeConfiguration<CityDocumentUploadRow>
{
	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<CityDocumentUploadRow> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		_ = builder.ToTable("city_document_uploads");
		_ = builder.HasKey(row => row.Url);
		_ = builder.Property(row => row.Url).HasColumnType("text").ValueGeneratedNever();
		_ = builder.Property(row => row.Content).HasColumnType("bytea").IsRequired();
		_ = builder.Property(row => row.ETag).HasColumnType("text");
		_ = builder.Property(row => row.LastModified).HasColumnType("text");
		_ = builder.Property(row => row.Sha256).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.ReceivedAtUtc).HasColumnType("timestamp with time zone"); // not-user-text: database column type, never shown
	}
	#endregion
}
