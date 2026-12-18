using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.ViewModels.Features.SpotCheck.Tracking;

namespace ParkingTracker.ViewModels.Tests.Features.SpotCheck;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="CoverageAnnouncer"/>: the first answer is only remembered, a change is announced when two
///              consecutive accurate checks show it, never from inaccurate or unknown answers, at most once a minute, and never
///              while the app is off screen.
/// </summary>
public sealed class CoverageAnnouncerTests
{
	#region Constants
	/// <summary>
	/// An accuracy that is good enough for an announcement.
	/// </summary>
	private const double Good = SpotDecider.MaxGpsAccuracyMetres;
	#endregion

	#region Static Instances
	/// <summary>
	/// The moment of the tests.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds an announcer that has seen a first accurate answer with the given status.
	/// </summary>
	/// <param name="status">The first status.</param>
	/// <returns>The announcer.</returns>
	private static CoverageAnnouncer SeenFirst(SpotStatus status)
	{
		var announcer = new CoverageAnnouncer();
		announcer.Observe(status, Good, Now, inBackground: false).Should().BeNull();
		return announcer;
	}
	#endregion

	#region Confirmation Tests
	/// <summary>
	/// Verifies that the first answer announces nothing.
	/// </summary>
	[Fact]
	public void Observe_FirstAnswer_ShouldAnnounceNothing()
	{
		new CoverageAnnouncer().Observe(SpotStatus.Pay, Good, Now, inBackground: false).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a change is announced by the second consecutive check that shows it, not the first.
	/// </summary>
	[Fact]
	public void Observe_ChangeSeenTwice_ShouldAnnounceOnTheSecond()
	{
		var announcer = SeenFirst(SpotStatus.Free);

		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(5), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(10), inBackground: false).Should().Be(SpotStatus.Pay);
	}

	/// <summary>
	/// Verifies that a change seen once and then undone announces nothing, as at a zone edge.
	/// </summary>
	[Fact]
	public void Observe_ChangeSeenOnceThenBack_ShouldAnnounceNothing()
	{
		var announcer = SeenFirst(SpotStatus.Free);

		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(5), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Free, Good, Now.AddSeconds(10), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(15), inBackground: false).Should().BeNull();
	}

	/// <summary>
	/// Verifies that the same status is not announced twice.
	/// </summary>
	[Fact]
	public void Observe_ChangeAlreadyAnnounced_ShouldNotAnnounceAgain()
	{
		var announcer = SeenFirst(SpotStatus.Free);
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(5), inBackground: false);
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(10), inBackground: false).Should().Be(SpotStatus.Pay);

		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(15), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(20), inBackground: false).Should().BeNull();
	}

	/// <summary>
	/// Verifies that an inaccurate or unknown answer is no confirmation and breaks the run of consecutive checks.
	/// </summary>
	/// <param name="status">The status of the breaking answer.</param>
	/// <param name="accuracy">The accuracy of the breaking answer.</param>
	[Theory]
	[InlineData(SpotStatus.Pay, Good + 1)]
	[InlineData(SpotStatus.Unknown, 5)]
	public void Observe_InaccurateOrUnknownAnswerBetween_ShouldBreakTheRun(SpotStatus status, double accuracy)
	{
		var announcer = SeenFirst(SpotStatus.Free);
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(5), inBackground: false).Should().BeNull();

		announcer.Observe(status, accuracy, Now.AddSeconds(10), inBackground: false).Should().BeNull();

		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(15), inBackground: false).Should().BeNull();
	}

	/// <summary>
	/// Verifies that an inaccurate first answer is not remembered as what the user knows, and a missing accuracy counts as inaccurate.
	/// </summary>
	[Fact]
	public void Observe_InaccurateFirstAnswer_ShouldNotBecomeTheKnownStatus()
	{
		var announcer = new CoverageAnnouncer();
		announcer.Observe(SpotStatus.Free, Good + 10, Now, inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Pay, null, Now.AddSeconds(5), inBackground: false).Should().BeNull();

		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(10), inBackground: false).Should().BeNull("this is the first accurate answer");
		announcer.Observe(SpotStatus.Free, Good, Now.AddSeconds(15), inBackground: false).Should().BeNull();
	}
	#endregion

	#region Rate Tests
	/// <summary>
	/// Verifies that a second change within a minute waits, and is announced by the next check once the minute has passed.
	/// </summary>
	[Fact]
	public void Observe_SecondChangeWithinAMinute_ShouldWaitForTheMinute()
	{
		var announcer = SeenFirst(SpotStatus.Free);
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(5), inBackground: false);
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(10), inBackground: false).Should().Be(SpotStatus.Pay);

		announcer.Observe(SpotStatus.Free, Good, Now.AddSeconds(15), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Free, Good, Now.AddSeconds(20), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Free, Good, Now.AddSeconds(69), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Free, Good, Now.AddSeconds(70), inBackground: false).Should().Be(SpotStatus.Free);
	}
	#endregion

	#region Background Tests
	/// <summary>
	/// Verifies that a change confirmed while the app is off screen announces nothing, and is not announced on the return either.
	/// </summary>
	[Fact]
	public void Observe_ChangeConfirmedInTheBackground_ShouldAnnounceNothingNowOrLater()
	{
		var announcer = SeenFirst(SpotStatus.Free);

		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(5), inBackground: true).Should().BeNull();
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(10), inBackground: true).Should().BeNull();

		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(20), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(25), inBackground: false).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a reset forgets what the user saw: the next answer is the first again.
	/// </summary>
	[Fact]
	public void Reset_AfterAnswers_ShouldMakeTheNextAnswerTheFirst()
	{
		var announcer = SeenFirst(SpotStatus.Free);
		announcer.Reset();

		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(5), inBackground: false).Should().BeNull();
		announcer.Observe(SpotStatus.Pay, Good, Now.AddSeconds(10), inBackground: false).Should().BeNull();
	}
	#endregion
}
