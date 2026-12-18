using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The mapping that the encrypted account resources of ADR-0043 share: the account identifier is the primary key and
///              a foreign key to <c>user_accounts</c> that cascades on delete, the revision is the concurrency token (so a save
///              that is based on a revision that was replaced meanwhile fails), the payload is <c>bytea</c> and the day is
///              <c>date</c>. The aggregate's own <c>Version</c> is not stored, because the revision does that job. Each resource
///              names its own table.
/// </summary>
/// <typeparam name="TResource">The resource the table holds.</typeparam>
internal abstract class AccountResourceConfiguration<TResource> : IEntityTypeConfiguration<TResource>
	where TResource : EncryptedAccountResource
{
	#region Properties
	/// <summary>
	/// Gets the name of the table of the resource.
	/// </summary>
	protected abstract string TableName { get; }
	#endregion

	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<TResource> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.ToTable(TableName);
		builder.HasKey(resource => resource.Id);
		builder.Property(resource => resource.Id).HasConversion(id => id.Value, value => new UserAccountId(value)).ValueGeneratedNever();
		builder.Property(resource => resource.Revision).IsConcurrencyToken();
		builder.Property(resource => resource.SchemaVersion);
		builder.Property(resource => resource.KeyId).HasColumnType("text").HasMaxLength(EncryptedProfile.KeyIdLength);
		builder.Property(resource => resource.Payload).HasColumnType("bytea");
		builder.Property(resource => resource.UpdatedOn).HasColumnType("date");
		builder.Ignore(resource => resource.Version);
		builder.Ignore(resource => resource.NextRevision);
		builder.HasOne<UserAccount>().WithOne().HasForeignKey<TResource>(resource => resource.Id).IsRequired().OnDelete(DeleteBehavior.Cascade);
	}
	#endregion
}
