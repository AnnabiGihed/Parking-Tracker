using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.RefreshJobs.Features.Startup;

namespace ParkingTracker.RefreshJobs.Tests.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SeededCoverageAreas"/>: the seeds are the region and the 19 municipalities, each seed
///              creates a valid area with a known code, every scheduled job is a job that the area serves, and the daily municipal
///              runs are unique, five minutes apart and inside the night window.
/// </summary>
public sealed class SeededCoverageAreasTests
{
	#region All Tests
	/// <summary>
	/// Verifies that the seeds are the region and the 19 municipalities, each known to the area codes.
	/// </summary>
	[Fact]
	public void All_ShouldBeTheRegionAndTheNineteenMunicipalities()
	{
		var municipalities = SeededCoverageAreas.All.Where(seed => seed.Kind == AreaKind.Municipality).ToList();

		SeededCoverageAreas.All.Should().HaveCount(20);
		SeededCoverageAreas.All[0].Code.Should().Be("region");
		municipalities.Should().HaveCount(AreaCode.MunicipalityCount);
		municipalities.Select(seed => AreaCode.Create(seed.Code).Value.NationalCode).Should().OnlyContain(code => code != null).And.OnlyHaveUniqueItems();
		municipalities.Select(seed => seed.Code).Should().Contain("bruxelles");
	}

	/// <summary>
	/// Verifies that the municipalities other than Bruxelles are scheduled for their daily refresh only.
	/// </summary>
	[Fact]
	public void All_ShouldScheduleOnlyTheDailyRefreshOfTheOtherMunicipalities()
	{
		var others = SeededCoverageAreas.All.Where(seed => seed.Kind == AreaKind.Municipality && !string.Equals(seed.Code, "bruxelles", StringComparison.Ordinal)).ToList();

		others.Should().HaveCount(18);
		others.Should().OnlyContain(seed => seed.Schedules.Count == 1 && seed.Schedules.ContainsKey(RefreshJob.Daily));
	}

	/// <summary>
	/// Verifies that the daily runs of the municipalities are at least five minutes apart and start between 02:30 and 04:59, so
	/// they never overlap and end before the deploy window closes.
	/// </summary>
	[Fact]
	public void All_ShouldSpaceTheDailyMunicipalRunsByFiveMinutesInsideTheNight()
	{
		var minutes = SeededCoverageAreas.All
			.Where(seed => seed.Kind == AreaKind.Municipality)
			.Select(seed => MinuteOfDay(seed.Schedules[RefreshJob.Daily].CronExpression))
			.Order()
			.ToList();

		minutes.Should().OnlyHaveUniqueItems();
		minutes.Should().OnlyContain(minute => minute >= (2 * 60) + 30 && minute < 5 * 60);
		minutes.Zip(minutes.Skip(1), (first, second) => second - first).Should().OnlyContain(gap => gap >= 5);
	}

	/// <summary>
	/// Verifies that each seed creates an area and that every job it schedules is one of the jobs of that area.
	/// </summary>
	[Fact]
	public void All_ShouldScheduleOnlyTheJobsOfEachArea()
	{
		foreach (var seed in SeededCoverageAreas.All)
		{
			var area = CoverageArea.Create(AreaCode.Create(seed.Code).Value, seed.Kind);

			area.IsSuccess.Should().BeTrue(seed.Code);
			area.Value.Jobs.Should().Contain(seed.Schedules.Keys, seed.Code);
			seed.Schedules.Values.Should().OnlyContain(schedule => schedule.Enabled);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the minute of the day of a daily cron expression of the form <c>m h * * *</c>.
	/// </summary>
	/// <param name="cron">The cron expression.</param>
	/// <returns>The minute of the day.</returns>
	private static int MinuteOfDay(string cron)
	{
		var fields = cron.Split(' ');
		return (int.Parse(fields[1], System.Globalization.CultureInfo.InvariantCulture) * 60) + int.Parse(fields[0], System.Globalization.CultureInfo.InvariantCulture);
	}
	#endregion
}
