using ParkingTracker.ShadowCompare.Features.Points;
using ParkingTracker.ShadowCompare.Features.Runs;

namespace ParkingTracker.ShadowCompare.Tests.Features;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Proves the pure schedule: the next run time (hourly at :35, 07:00 to 22:00 Brussels time) and the rotation of the points.
/// </summary>
public sealed class ShadowScheduleTests
{
	#region Fields
	/// <summary>
	/// The Brussels time zone.
	/// </summary>
	private static readonly TimeZoneInfo Brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");
	#endregion

	#region Tests
	/// <summary>
	/// Before the first hour, the run is at 07:35 local time.
	/// </summary>
	[Fact]
	public void NextRun_BeforeTheFirstHour_ShouldBeSevenThirtyFiveLocal()
	{
		var next = ShadowSchedule.NextRun(new DateTimeOffset(2026, 12, 4, 3, 0, 0, TimeSpan.Zero), new ShadowOptions(), Brussels);
		next.Should().Be(new DateTimeOffset(2026, 12, 4, 6, 35, 0, TimeSpan.Zero));
	}

	/// <summary>
	/// During the day, the run is at the next :35.
	/// </summary>
	[Fact]
	public void NextRun_DuringTheDay_ShouldBeTheNextHalfPastThirtyFive()
	{
		var next = ShadowSchedule.NextRun(new DateTimeOffset(2026, 12, 4, 10, 40, 0, TimeSpan.Zero), new ShadowOptions(), Brussels);
		next.Should().Be(new DateTimeOffset(2026, 12, 4, 11, 35, 0, TimeSpan.Zero));
	}

	/// <summary>
	/// After the last run of the day, the next one is the following morning; in summer time the offset is two hours.
	/// </summary>
	[Fact]
	public void NextRun_AfterTheLastHour_ShouldBeTheNextMorningInLocalTime()
	{
		var next = ShadowSchedule.NextRun(new DateTimeOffset(2026, 7, 1, 20, 40, 0, TimeSpan.Zero), new ShadowOptions(), Brussels);
		next.Should().Be(new DateTimeOffset(2026, 7, 2, 5, 35, 0, TimeSpan.Zero));
	}

	/// <summary>
	/// A moment exactly at a run time gives the following run, never the same.
	/// </summary>
	[Fact]
	public void NextRun_AtARunTime_ShouldBeStrictlyLater()
	{
		var at = new DateTimeOffset(2026, 12, 4, 11, 35, 0, TimeSpan.Zero);
		ShadowSchedule.NextRun(at, new ShadowOptions(), Brussels).Should().Be(at.AddHours(1));
	}

	/// <summary>
	/// The points of two consecutive hours do not overlap while the list is long enough, and wrap at the end.
	/// </summary>
	[Fact]
	public void PointsOf_ShouldRotateAndWrap()
	{
		var points = Enumerable.Range(0, 25).Select(index => new ShadowPoint($"p{index}", "d", 50.84, 4.36, null)).ToList();
		var moment = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
		var first = ShadowSchedule.PointsOf(points, 10, moment);
		var second = ShadowSchedule.PointsOf(points, 10, moment.AddHours(1));
		first.Should().HaveCount(10);
		first.Select(point => point.Id).Should().OnlyHaveUniqueItems();
		first.Intersect(second).Should().BeEmpty();
		ShadowSchedule.PointsOf(points, 100, moment).Should().HaveCount(25);
		ShadowSchedule.PointsOf([], 10, moment).Should().BeEmpty();
	}
	#endregion
}
