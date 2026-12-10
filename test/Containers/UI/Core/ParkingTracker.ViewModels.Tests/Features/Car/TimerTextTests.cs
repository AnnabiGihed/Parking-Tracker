using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.ViewModels.Features.Car;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="TimerText"/>: the compact and spoken time left, the line under the ring and the length.
/// </summary>
public sealed class TimerTextTests
{
	#region Static Instances
	/// <summary>
	/// The moment the tests start at.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// UTC, for the tests whose moments are already in it.
	/// </summary>
	private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

	/// <summary>
	/// The phone's zone in Brussels, with its summer time.
	/// </summary>
	private static readonly TimeZoneInfo Brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");
	#endregion

	#region Compact Tests
	/// <summary>
	/// Verifies the compact text of the badge and the ring, with two digits for the minutes and zero for a time that is up.
	/// </summary>
	/// <param name="minutes">The minutes left.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData(65, "1:05")]
	[InlineData(28, "0:28")]
	[InlineData(600, "10:00")]
	[InlineData(-3, "0:00")]
	public void Compact_Minutes_ShouldWriteHoursAndMinutes(int minutes, string expected)
	{
		TimerText.Compact(TimeSpan.FromMinutes(minutes)).Should().Be(expected);
	}
	#endregion

	#region Spoken Tests
	/// <summary>
	/// Verifies the words of the accessible name of the Car tab, with the singular and the plural.
	/// </summary>
	/// <param name="minutes">The minutes left.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData(28, "28 minutes")]
	[InlineData(1, "1 minute")]
	[InlineData(60, "1 hour")]
	[InlineData(65, "1 hour 5 minutes")]
	[InlineData(120, "2 hours")]
	[InlineData(0, "less than a minute")]
	[InlineData(-5, "less than a minute")]
	public void Spoken_Minutes_ShouldWriteWords(int minutes, string expected)
	{
		TimerText.Spoken(TimeSpan.FromMinutes(minutes)).Should().Be(expected);
	}
	#endregion

	#region EndsAt Tests
	/// <summary>
	/// Verifies the line beside the ring while time is left.
	/// </summary>
	[Fact]
	public void EndsAt_TimeLeft_ShouldSayEndsAtWhen()
	{
		TimerText.EndsAt(new ParkingTimer(Now.AddMinutes(90), 90), Now, Utc).Should().Be("Ends at 11:30");
	}

	/// <summary>
	/// Verifies that a timer read back from the store in UTC shows its end in the phone's offset, not one hour behind.
	/// </summary>
	[Fact]
	public void EndsAt_TimerStoredInUtc_ShouldShowTheEndInTheOffsetOfNow()
	{
		var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(1));
		var storedEnd = new DateTimeOffset(2026, 12, 10, 11, 30, 0, TimeSpan.Zero);

		TimerText.EndsAt(new ParkingTimer(storedEnd, 30), now, Brussels).Should().Be("Ends at 12:30");
	}

	/// <summary>
	/// Verifies that a timer set before the change to summer time shows its end in summer time: 22:00 plus 8 hours on the
	/// night of 28 to 29 March 2026 ends at 07:00 in Brussels, not 06:00.
	/// </summary>
	[Fact]
	public void EndsAt_EndAfterTheChangeToSummerTime_ShouldShowTheEndInSummerTime()
	{
		var now = new DateTimeOffset(2026, 3, 28, 22, 0, 0, TimeSpan.FromHours(1));

		TimerText.EndsAt(new ParkingTimer(now.AddHours(8), 480), now, Brussels).Should().Be("Ends at 07:00");
	}

	/// <summary>
	/// Verifies the line beside the ring once the end passed.
	/// </summary>
	[Fact]
	public void EndsAt_EndPassed_ShouldSayTheTimeIsOver()
	{
		TimerText.EndsAt(new ParkingTimer(Now.AddMinutes(-1), 90), Now, Utc).Should().Be("Your parking time is over.");
	}
	#endregion

	#region Length Tests
	/// <summary>
	/// Verifies how a length is written.
	/// </summary>
	/// <param name="minutes">The length in minutes.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData(30, "30 min")]
	[InlineData(60, "1 h")]
	[InlineData(90, "1 h 30 min")]
	[InlineData(180, "3 h")]
	public void Length_Minutes_ShouldWriteMinutesOrHours(int minutes, string expected)
	{
		TimerText.Length(minutes).Should().Be(expected);
	}
	#endregion

	#region Guard Tests
	/// <summary>
	/// Verifies that a missing timer is rejected.
	/// </summary>
	[Fact]
	public void EndsAt_NullTimer_ShouldThrowArgumentNullException()
	{
		var endsAt = () => TimerText.EndsAt(null!, Now, Utc); // null on purpose: proves the guard clause rejects it

		endsAt.Should().Throw<ArgumentNullException>();
	}

	/// <summary>
	/// Verifies that a missing time zone is rejected.
	/// </summary>
	[Fact]
	public void EndsAt_NullZone_ShouldThrowArgumentNullException()
	{
		var endsAt = () => TimerText.EndsAt(new ParkingTimer(Now.AddMinutes(90), 90), Now, null!); // null on purpose: proves the guard clause rejects it

		endsAt.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
