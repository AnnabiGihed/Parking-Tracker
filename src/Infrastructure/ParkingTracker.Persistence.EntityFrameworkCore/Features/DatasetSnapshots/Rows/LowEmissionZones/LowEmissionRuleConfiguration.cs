using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.LowEmissionZones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="LowEmissionRuleRow"/> to <c>reference_lez_rules</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/>.
/// </summary>
internal sealed class LowEmissionRuleConfiguration : SnapshotRowConfiguration<LowEmissionRuleRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "reference_lez_rules";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<LowEmissionRuleRow> builder)
	{
		_ = builder.Property(row => row.FuelGroup).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Step).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Allowed).HasColumnType("boolean");
		_ = builder.Property(row => row.LastAllowedDay).HasColumnType("date");
		_ = builder.Property(row => row.RulesReadOn).HasColumnType("date");
	}
	#endregion
}
