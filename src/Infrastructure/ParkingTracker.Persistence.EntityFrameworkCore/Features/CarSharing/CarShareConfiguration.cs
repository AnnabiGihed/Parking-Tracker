using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="CarShare"/> to <c>car_shares</c> (ADR-0058). The owner is the primary key and the member is unique;
///              both are foreign keys to <c>user_accounts</c> that cascade, so deleting either account ends the sharing. The code
///              hash is unique and a concurrency token, so two joins with one code cannot both succeed. Check constraints keep the
///              owner from being the member, and the member with its revision base, and the hash with its expiry, together. The
///              aggregate's own <c>Version</c> is not stored.
/// </summary>
internal sealed class CarShareConfiguration : IEntityTypeConfiguration<CarShare>
{
	#region Constants
	/// <summary>
	/// The length of a hash written in hexadecimal.
	/// </summary>
	private const int HashLength = 64;
	#endregion

	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<CarShare> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.ToTable("car_shares", table =>
		{
			table.HasCheckConstraint("ck_car_shares_member_is_not_owner", "member_account_id <> owner_account_id"); // not-user-text: database constraint, never shown
			table.HasCheckConstraint("ck_car_shares_member_with_revision_base", "(member_account_id IS NULL) = (revision_base IS NULL)"); // not-user-text: database constraint, never shown
			table.HasCheckConstraint("ck_car_shares_code_with_expiry", "(code_hash IS NULL) = (code_expires_at IS NULL)"); // not-user-text: database constraint, never shown
		});
		builder.HasKey(share => share.Id);
		builder.Property(share => share.Id).HasColumnName("owner_account_id").HasConversion(id => id.Value, value => new UserAccountId(value)).ValueGeneratedNever();
		builder.Property(share => share.MemberId).HasColumnName("member_account_id").HasConversion(id => id!.Value, value => new UserAccountId(value));
		builder.Property(share => share.CodeHash)
			.HasColumnName("code_hash")
			.HasConversion(hash => hash!.Value, text => ShareCodeHash.Create(text).Value)
			.HasColumnType("text")
			.HasMaxLength(HashLength)
			.IsConcurrencyToken();
		builder.HasIndex(share => share.CodeHash).IsUnique();
		builder.Property(share => share.CodeExpiresAt).HasColumnName("code_expires_at").HasColumnType("timestamp with time zone"); // not-user-text: database column type, never shown
		builder.Property(share => share.RevisionBase).HasColumnName("revision_base");
		builder.Property(share => share.JoinedOn).HasColumnName("joined_on").HasColumnType("date");
		builder.Ignore(share => share.Version);
		builder.HasOne<UserAccount>().WithOne().HasForeignKey<CarShare>(share => share.Id).IsRequired().OnDelete(DeleteBehavior.Cascade);
		builder.HasOne<UserAccount>().WithOne().HasForeignKey<CarShare>(share => share.MemberId).IsRequired(false).OnDelete(DeleteBehavior.Cascade);
	}
	#endregion
}
