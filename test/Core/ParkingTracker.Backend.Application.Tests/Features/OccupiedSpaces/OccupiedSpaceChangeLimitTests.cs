using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;

namespace ParkingTracker.Backend.Application.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="OccupiedSpaceChangeLimit"/> (ADR-0054): one account can colour only a few spaces in an hour, and
///              its limit does not touch another account.
/// </summary>
public sealed class OccupiedSpaceChangeLimitTests
{
	#region Static Instances
	/// <summary>
	/// The moment of the first change.
	/// </summary>
	private static readonly DateTimeOffset Start = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the limit refuses one change too many, for that account only, until an hour has passed.
	/// </summary>
	[Fact]
	public void TryRecord_PastTheLimit_ShouldRefuseUntilAnHourHasPassed()
	{
		var limit = new OccupiedSpaceChangeLimit();
		var account = Guid.NewGuid();
		for (var change = 0; change < OccupiedSpaceRules.MaximumChangesPerHour; change++)
		{
			limit.TryRecord(account, Start).Should().BeTrue();
		}

		limit.TryRecord(account, Start.AddMinutes(59)).Should().BeFalse();
		limit.TryRecord(Guid.NewGuid(), Start.AddMinutes(59)).Should().BeTrue();
		limit.TryRecord(account, Start.AddMinutes(60)).Should().BeTrue();
	}
	#endregion
}
