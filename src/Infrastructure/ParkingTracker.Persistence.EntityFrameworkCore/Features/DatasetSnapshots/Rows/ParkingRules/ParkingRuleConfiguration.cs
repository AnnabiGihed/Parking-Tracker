using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ParkingRules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="ParkingRuleRow"/> to <c>parking_rules</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/>.
/// </summary>
internal sealed class ParkingRuleConfiguration : SnapshotRowConfiguration<ParkingRuleRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "parking_rules";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<ParkingRuleRow> builder)
	{
		_ = builder.Property(row => row.Code).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.ZoneType).HasColumnType("text");
		_ = builder.Property(row => row.Name).HasColumnType("text");
		_ = builder.Property(row => row.PaidDays).HasColumnType("integer[]");
		_ = builder.Property(row => row.StartHour).HasColumnType("text");
		_ = builder.Property(row => row.EndHour).HasColumnType("text");
		_ = builder.Property(row => row.Charge60).HasColumnType("numeric");
		_ = builder.Property(row => row.Fee).HasColumnType("numeric");
		_ = builder.Property(row => row.ActiveFrom).HasColumnType("text");
		_ = builder.Property(row => row.DisabledOn).HasColumnType("text");
		_ = builder.HasIndex(row => new { row.SnapshotId, row.Code });
	}
	#endregion
}
