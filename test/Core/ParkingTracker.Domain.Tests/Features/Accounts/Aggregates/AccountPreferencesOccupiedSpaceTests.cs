using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;

namespace ParkingTracker.Domain.Tests.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the separate consent to show the exact space of the car on <see cref="AccountPreferences"/> (ADR-0054): it is
///              off until given, apart from the anonymous sharing, counts only for a published notice, and is kept as a record when withdrawn.
/// </summary>
public sealed class AccountPreferencesOccupiedSpaceTests
{
	#region Static Instances
	/// <summary>
	/// The day of the first write.
	/// </summary>
	private static readonly DateOnly Today = new(2026, 12, 23);
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the anonymous sharing never gives the consent to show the exact space.
	/// </summary>
	[Fact]
	public void GiveAvailabilityConsent_ShouldNotShareTheExactSpace()
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);

		preferences.GiveAvailabilityConsent("v1", Today);

		preferences.ShareOccupiedSpace.Should().BeFalse();
		preferences.HasCurrentOccupiedSpaceConsent.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the consent records its day and notice, and that a withdrawal keeps both.
	/// </summary>
	[Fact]
	public void GiveThenWithdraw_ShouldKeepTheRecord()
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);

		preferences.GiveOccupiedSpaceConsent(OccupiedSpaceRules.NoticeVersion, Today);
		preferences.HasCurrentOccupiedSpaceConsent.Should().BeTrue();
		preferences.WithdrawOccupiedSpaceConsent(Today.AddDays(1));

		preferences.HasCurrentOccupiedSpaceConsent.Should().BeFalse();
		preferences.ShareOccupiedSpace.Should().BeFalse();
		preferences.ShareOccupiedSpaceSince.Should().Be(Today);
		preferences.OccupiedSpaceNoticeVersion.Should().Be(OccupiedSpaceRules.NoticeVersion);
	}

	/// <summary>
	/// Verifies that a consent to a notice that is no longer accepted does not count, although it is still switched on.
	/// </summary>
	[Fact]
	public void HasCurrentOccupiedSpaceConsent_WithAnUnknownNotice_ShouldBeFalse()
	{
		var preferences = AccountPreferences.CreateEmpty(UserAccountId.New(), Today);

		preferences.GiveOccupiedSpaceConsent("old", Today);

		preferences.ShareOccupiedSpace.Should().BeTrue();
		preferences.HasCurrentOccupiedSpaceConsent.Should().BeFalse();
	}
	#endregion
}
