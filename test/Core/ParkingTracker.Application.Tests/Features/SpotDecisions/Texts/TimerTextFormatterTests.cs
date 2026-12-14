using System.Globalization;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.Application.Tests.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="TimerTextFormatter"/>: the texts of the reminders are the ones of the first version in English
///              and are translated, and the street follows the sentence.
/// </summary>
public sealed class TimerTextFormatterTests
{
	#region Static Instances
	/// <summary>
	/// The start of the tests.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
	#endregion

	#region Body Tests
	/// <summary>
	/// Verifies the English texts of the first version, with the street after the sentence.
	/// </summary>
	[Fact]
	public void Alarms_LongTimerWithStreet_ShouldWriteTheFirstVersionTexts()
	{
		var plan = ParkingTimer.StartingAt(60, Now).Plan(Now, " Avenue Louise 216 ");

		var alarms = TimerTextFormatter.Alarms(plan, CultureInfo.GetCultureInfo("en"));

		alarms.Select(alarm => alarm.Body).Should().Equal(
			"10 minutes left on your parking · Avenue Louise 216",
			"Your parking time is over. · Avenue Louise 216");
		alarms.Select(alarm => alarm.Id).Should().Equal(ParkingTimer.WarningId, ParkingTimer.EndId);
	}

	/// <summary>
	/// Verifies that the reminders are written without a street when none is known, in every language.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="expectedEnd">The words that the end reminder contains.</param>
	[Theory]
	[InlineData("en", "Your parking time is over.")]
	[InlineData("fr", "stationnement")]
	[InlineData("nl", "parkeertijd")]
	public void Body_EndWithoutStreet_ShouldBeWrittenInTheLanguage(string language, string expectedEnd)
	{
		var text = TimerTextFormatter.Body(ReminderKind.End, 0, string.Empty, CultureInfo.GetCultureInfo(language));

		text.Should().Contain(expectedEnd).And.NotContain("{").And.NotContain("·");
	}

	/// <summary>
	/// Verifies that the warning names the minutes left in every language.
	/// </summary>
	/// <param name="language">The language.</param>
	[Theory]
	[InlineData("en")]
	[InlineData("fr")]
	[InlineData("nl")]
	public void Body_WarningWithStreet_ShouldNameMinutesAndStreet(string language)
	{
		TimerTextFormatter.Body(ReminderKind.Warning, 10, "Rue X", CultureInfo.GetCultureInfo(language)).Should().Contain("10").And.Contain("Rue X");
	}

	/// <summary>
	/// Verifies that a missing street is refused.
	/// </summary>
	[Fact]
	public void Body_NullStreet_ShouldThrow()
	{
		var act = () => TimerTextFormatter.Body(ReminderKind.End, 0, null!, CultureInfo.InvariantCulture);

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
