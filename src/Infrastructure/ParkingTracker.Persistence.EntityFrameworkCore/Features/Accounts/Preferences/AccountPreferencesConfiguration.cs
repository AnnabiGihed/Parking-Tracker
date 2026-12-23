using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Preferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AccountPreferences"/> to <c>account_preferences</c> (ADR-0043, ADR-0044): the account identifier is the
///              primary key and a foreign key to <c>user_accounts</c> that cascades on delete, the language is the two-letter code in a
///              nullable <c>text</c> column, the colour scheme and the navigation app are the names of their enumerations in nullable
///              <c>text</c> columns, the five map layer switches are nullable <c>boolean</c> columns (all null when never chosen) and the
///              day is <c>date</c>. The consent to share spot availability (ADR-0045) is a <c>boolean</c> that defaults to false, the day it was
///              given and the version of the notice, in snake case columns, and so is the consent to show the exact space (ADR-0054). There is no concurrency token: writes are last-write-wins. The
///              aggregate's own <c>Version</c> is not stored.
/// </summary>
internal sealed class AccountPreferencesConfiguration : IEntityTypeConfiguration<AccountPreferences>
{
	#region Constants
	/// <summary>
	/// The length of a language code.
	/// </summary>
	private const int LanguageCodeLength = 2;

	/// <summary>
	/// The most characters of the name of a colour scheme or a navigation app.
	/// </summary>
	private const int MaximumEnumNameLength = 16;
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
			.HasConversion(language => language!.Code, code => AppLanguage.Parse(code).Value)
			.HasColumnType("text")
			.HasMaxLength(LanguageCodeLength)
			.IsRequired(false);
		builder.Property(preferences => preferences.Appearance).HasConversion<string>().HasColumnType("text").HasMaxLength(MaximumEnumNameLength);
		builder.Property(preferences => preferences.NavigationApp).HasConversion<string>().HasColumnType("text").HasMaxLength(MaximumEnumNameLength);
		builder.ComplexProperty(preferences => preferences.MapLayers, layers =>
		{
			layers.Property(settings => settings.Streets).HasColumnName("MapLayersStreets");
			layers.Property(settings => settings.Spaces).HasColumnName("MapLayersSpaces");
			layers.Property(settings => settings.Works).HasColumnName("MapLayersWorks");
			layers.Property(settings => settings.CarParks).HasColumnName("MapLayersCarParks");
			layers.Property(settings => settings.Chargers).HasColumnName("MapLayersChargers");
		});
		builder.Property(preferences => preferences.ShareAvailability).HasColumnName("share_availability").HasDefaultValue(false);
		builder.Property(preferences => preferences.ShareAvailabilitySince).HasColumnName("share_availability_since").HasColumnType("date");
		builder.Property(preferences => preferences.AvailabilityNoticeVersion).HasColumnName("availability_notice_version").HasColumnType("text").HasMaxLength(AccountPreferences.MaximumNoticeVersionLength);
		builder.Property(preferences => preferences.ShowAvailabilityLayer).HasColumnName("show_availability_layer").HasDefaultValue(false);
		builder.Property(preferences => preferences.ShareOccupiedSpace).HasColumnName("share_occupied_space").HasDefaultValue(false);
		builder.Property(preferences => preferences.ShareOccupiedSpaceSince).HasColumnName("share_occupied_space_since").HasColumnType("date");
		builder.Property(preferences => preferences.OccupiedSpaceNoticeVersion).HasColumnName("occupied_space_notice_version").HasColumnType("text").HasMaxLength(AccountPreferences.MaximumNoticeVersionLength);
		builder.Property(preferences => preferences.UpdatedOn).HasColumnType("date");
		builder.Ignore(preferences => preferences.Version);
		builder.HasOne<UserAccount>().WithOne().HasForeignKey<AccountPreferences>(preferences => preferences.Id).IsRequired().OnDelete(DeleteBehavior.Cascade);
	}
	#endregion
}
