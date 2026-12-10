using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AccountPreferences"/> to <c>account_preferences</c> (ADR-0044): the account identifier is the primary
///              key and a foreign key to <c>user_accounts</c> that cascades on delete, the language is the two-letter code in a
///              <c>text</c> column and the day is <c>date</c>. There is no concurrency token: writes are last-write-wins. The
///              aggregate's own <c>Version</c> is not stored.
/// </summary>
internal sealed class AccountPreferencesConfiguration : IEntityTypeConfiguration<AccountPreferences>
{
	#region Constants
	/// <summary>
	/// The length of a language code.
	/// </summary>
	private const int LanguageCodeLength = 2;
	#endregion

	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<AccountPreferences> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.ToTable("account_preferences");
		builder.HasKey(preferences => preferences.Id);
		builder.Property(preferences => preferences.Id).HasConversion(id => id.Value, value => new UserAccountId(value)).ValueGeneratedNever();
		builder.Property(preferences => preferences.Language)
			.HasConversion(language => language.Code, code => AppLanguage.Parse(code).Value)
			.HasColumnType("text")
			.HasMaxLength(LanguageCodeLength);
		builder.Property(preferences => preferences.UpdatedOn).HasColumnType("date");
		builder.Ignore(preferences => preferences.Version);
		builder.HasOne<UserAccount>().WithOne().HasForeignKey<AccountPreferences>(preferences => preferences.Id).IsRequired().OnDelete(DeleteBehavior.Cascade);
	}
	#endregion
}
