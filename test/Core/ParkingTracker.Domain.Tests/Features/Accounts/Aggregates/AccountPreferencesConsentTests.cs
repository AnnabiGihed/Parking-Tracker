using ParkingTracker.Domain.Features.Accounts.Aggregates;

namespace ParkingTracker.Domain.Tests.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the consent to share spot availability on <see cref="AccountPreferences"/> (ADR-0045 section 4): off until
///              given, the day and the notice version recorded when it is given, the day kept while the same version stays consented to,
///              and both kept as the record when it is withdrawn.
/// </summary>
public sealed class AccountPreferencesConsentTests
{
	#region Static Instances
	/// <summary>
	/// The day of the first write.
	/// </summary>
	private static readonly DateOnly Today = new(2026, 12, 18);
	#endregion

	#region Default Tests
	/// <summary>
	/// Verifies that new preferences do not consent and hold no day and no version.
	/// </summary>
	[Fact]
	public void CreateEmpty_ShouldNotConsent()
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);

		preferences.ShareAvailability.Should().BeFalse();
		preferences.ShareAvailabilitySince.Should().BeNull();
		preferences.AvailabilityNoticeVersion.Should().BeNull();
	}
	#endregion

	#region Give Tests
	/// <summary>
	/// Verifies that giving the consent records the day and the notice version.
	/// </summary>
	[Fact]
	public void GiveAvailabilityConsent_ShouldRecordTheDayAndTheVersion()
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);

		preferences.GiveAvailabilityConsent("2026-12-18", Today);

		preferences.ShareAvailability.Should().BeTrue();
		preferences.ShareAvailabilitySince.Should().Be(Today);
		preferences.AvailabilityNoticeVersion.Should().Be("2026-12-18");
	}

	/// <summary>
	/// Verifies that giving the same consent again keeps the first day, and that a new notice version is a new consent with a new day.
	/// </summary>
	[Fact]
	public void GiveAvailabilityConsent_Again_ShouldKeepTheDayForTheSameVersionAndMoveItForANewOne()
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);
		preferences.GiveAvailabilityConsent("v1", Today);

		preferences.GiveAvailabilityConsent("v1", Today.AddDays(3));
		preferences.ShareAvailabilitySince.Should().Be(Today);

		preferences.GiveAvailabilityConsent("v2", Today.AddDays(5));
		preferences.ShareAvailabilitySince.Should().Be(Today.AddDays(5));
		preferences.AvailabilityNoticeVersion.Should().Be("v2");
	}

	/// <summary>
	/// Verifies that a blank notice version is refused.
	/// </summary>
	/// <param name="version">The version.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void GiveAvailabilityConsent_BlankVersion_ShouldThrow(string version)
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);

		((Action)(() => preferences.GiveAvailabilityConsent(version, Today))).Should().Throw<ArgumentException>();
	}
	#endregion

	#region Layer Tests
	/// <summary>
	/// Verifies that the layer is not shown until chosen, and that choosing it stamps the day without touching the consent.
	/// </summary>
	[Fact]
	public void ChangeAvailabilityLayer_ShouldStoreTheChoiceAndStampTheDay()
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);
		preferences.ShowAvailabilityLayer.Should().BeFalse();

		preferences.ChangeAvailabilityLayer(true, Today.AddDays(1));

		preferences.ShowAvailabilityLayer.Should().BeTrue();
		preferences.ShareAvailability.Should().BeFalse();
		preferences.UpdatedOn.Should().Be(Today.AddDays(1));
	}
	#endregion

	#region Withdraw Tests
	/// <summary>
	/// Verifies that withdrawing switches the consent off and keeps the day and the version as the record.
	/// </summary>
	[Fact]
	public void WithdrawAvailabilityConsent_ShouldKeepTheDayAndTheVersion()
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);
		preferences.GiveAvailabilityConsent("v1", Today);

		preferences.WithdrawAvailabilityConsent(Today.AddDays(2));

		preferences.ShareAvailability.Should().BeFalse();
		preferences.ShareAvailabilitySince.Should().Be(Today);
		preferences.AvailabilityNoticeVersion.Should().Be("v1");
		preferences.UpdatedOn.Should().Be(Today.AddDays(2));
	}
	#endregion
}
