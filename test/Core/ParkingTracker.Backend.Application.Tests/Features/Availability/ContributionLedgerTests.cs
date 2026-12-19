using ParkingTracker.Backend.Application.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ContributionLedger"/> (ADR-0045 section 3): one voice per account, segment and kind in 30
///              minutes, the expiry of an entry, a restart that forgets, threads that race on one account, and the bound on its memory.
/// </summary>
public sealed class ContributionLedgerTests
{
	#region Fields
	/// <summary>
	/// The moment the tests give the ledger; a test moves it to let time pass.
	/// </summary>
	private DateTimeOffset now = new(2026, 12, 18, 14, 0, 0, TimeSpan.Zero);
	#endregion

	#region One Voice Tests
	/// <summary>
	/// Verifies that a second contribution of the same kind for the same segment by the same account is refused.
	/// </summary>
	[Fact]
	public void TryRecord_SameAccountSegmentAndKind_ShouldAcceptOnlyTheFirst()
	{
		var ledger = new ContributionLedger();
		var account = Guid.NewGuid();

		ledger.TryRecord(account, "seg", ContributionKind.Left, now).Should().BeTrue();
		ledger.TryRecord(account, "seg", ContributionKind.Left, now).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the other kind, another segment and another account each have a voice of their own.
	/// </summary>
	[Fact]
	public void TryRecord_OtherKindSegmentOrAccount_ShouldBeAccepted()
	{
		var ledger = new ContributionLedger();
		var account = Guid.NewGuid();
		_ = ledger.TryRecord(account, "seg", ContributionKind.Left, now);

		ledger.TryRecord(account, "seg", ContributionKind.Parked, now).Should().BeTrue();
		ledger.TryRecord(account, "other", ContributionKind.Left, now).Should().BeTrue();
		ledger.TryRecord(Guid.NewGuid(), "seg", ContributionKind.Left, now).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the voice is back exactly 30 minutes later, and not a second before.
	/// </summary>
	[Fact]
	public void TryRecord_AfterThirtyMinutes_ShouldAcceptAgain()
	{
		var ledger = new ContributionLedger();
		var account = Guid.NewGuid();
		_ = ledger.TryRecord(account, "seg", ContributionKind.Left, now);

		now += TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1);
		ledger.TryRecord(account, "seg", ContributionKind.Left, now).Should().BeFalse("29 minutes 59 seconds is still inside the window");

		now += TimeSpan.FromSeconds(1);
		ledger.TryRecord(account, "seg", ContributionKind.Left, now).Should().BeTrue("the entry expired");
	}

	/// <summary>
	/// Verifies that a restart, a new ledger with a new key, forgets what the old one knew: at most one extra count can follow.
	/// </summary>
	[Fact]
	public void TryRecord_AfterARestart_ShouldForgetTheEarlierContributions()
	{
		var account = Guid.NewGuid();
		_ = new ContributionLedger().TryRecord(account, "seg", ContributionKind.Left, now);

		new ContributionLedger().TryRecord(account, "seg", ContributionKind.Left, now).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that many threads that send the same contribution at once give exactly one acceptance.
	/// </summary>
	[Fact]
	public void TryRecord_ConcurrentEventsFromOneAccount_ShouldAcceptExactlyOne()
	{
		var ledger = new ContributionLedger();
		var account = Guid.NewGuid();
		var accepted = 0;

		Parallel.For(0, 500, _ =>
		{
			if (ledger.TryRecord(account, "seg", ContributionKind.Left, now))
			{
				Interlocked.Increment(ref accepted);
			}
		});

		accepted.Should().Be(1);
	}
	#endregion

	#region Bound Tests
	/// <summary>
	/// Verifies that a full ledger refuses new contributions instead of growing, and takes them again once entries expire.
	/// </summary>
	[Fact]
	public void TryRecord_WhenFull_ShouldRefuseUntilEntriesExpire()
	{
		var ledger = new ContributionLedger();
		for (var index = 0; index < ContributionLedger.MaximumEntries; index++)
		{
			ledger.TryRecord(Guid.NewGuid(), "seg", ContributionKind.Left, now).Should().BeTrue();
		}

		ledger.TryRecord(Guid.NewGuid(), "seg", ContributionKind.Left, now).Should().BeFalse("the memory is bounded");

		now += TimeSpan.FromMinutes(31);
		ledger.TryRecord(Guid.NewGuid(), "seg", ContributionKind.Left, now).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a missing segment key is refused.
	/// </summary>
	[Fact]
	public void TryRecord_MissingSegmentKey_ShouldThrow()
	{
		((Func<object>)(() => new ContributionLedger().TryRecord(Guid.NewGuid(), string.Empty, ContributionKind.Left, now))).Should().Throw<ArgumentException>();
	}
	#endregion
}
