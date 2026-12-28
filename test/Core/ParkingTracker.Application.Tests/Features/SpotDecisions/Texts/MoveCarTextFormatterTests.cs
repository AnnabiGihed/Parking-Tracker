using System.Globalization;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;

namespace ParkingTracker.Application.Tests.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="MoveCarTextFormatter"/>: the alert of each kind and the line of the Car tab, in Brussels
///              time and in the three languages.
/// </summary>
public sealed class MoveCarTextFormatterTests
{
	#region Static Instances
	/// <summary>
	/// The English culture.
	/// </summary>
	private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

	/// <summary>
	/// Monday 16 November 2026, 12:00 in Brussels.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 16, 11, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// Tuesday 09:00 in Brussels, given in UTC.
	/// </summary>
	private static readonly DateTimeOffset Start = new(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
	#endregion

	#region Alert Tests
	/// <summary>
	/// Verifies the sentence of each kind, with the Brussels time and the street.
	/// </summary>
	/// <param name="kind">The kind of alert.</param>
	/// <param name="expected">The text.</param>
	[Theory]
	[InlineData(MoveCarKind.Pay, "Paid hours start at 09:00 where your car is parked. Move your car or pay. · Rue Test")]
	[InlineData(MoveCarKind.Disc, "The parking disc is required from 09:00 where your car is parked. · Rue Test")]
	[InlineData(MoveCarKind.Check, "Paid hours start at 09:00 where your car is parked. Check whether your card covers this place. · Rue Test")]
	public void Body_EachKind_ShouldWriteItsSentence(MoveCarKind kind, string expected)
	{
		MoveCarTextFormatter.Body(Reminder(kind, "Rue Test"), English).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that every language has its own title and sentences, and that the alarms belong to the paid hours group.
	/// </summary>
	/// <param name="language">The language.</param>
	[Theory]
	[InlineData("fr")]
	[InlineData("nl")]
	public void Body_OtherLanguage_ShouldBeTranslated(string language)
	{
		var culture = CultureInfo.GetCultureInfo(language);

		MoveCarTextFormatter.Title(culture).Should().NotBe(MoveCarTextFormatter.Title(English));
		foreach (var kind in Enum.GetValues<MoveCarKind>())
		{
			MoveCarTextFormatter.Body(Reminder(kind, string.Empty), culture).Should().Contain("09:00").And.NotBe(MoveCarTextFormatter.Body(Reminder(kind, string.Empty), English));
		}

		MoveCarTextFormatter.Line(Start, true, Now, culture).Should().Contain("09:00").And.Contain("08:30");
		MoveCarTextFormatter.Alarms([Reminder(MoveCarKind.Pay, string.Empty)], culture).Should().ContainSingle().Which.Group.Should().Be(ReminderGroup.PaidHours);
	}
	#endregion

	#region Line Tests
	/// <summary>
	/// Verifies the line for a start tomorrow, with and without the warning.
	/// </summary>
	[Fact]
	public void Line_StartTomorrow_ShouldNameTheDayAndTheAlertTime()
	{
		MoveCarTextFormatter.Line(Start, true, Now, English).Should().Be("Paid hours start tomorrow at 09:00. We'll warn you at 08:30.");
		MoveCarTextFormatter.Line(Start, false, Now, English).Should().Be("Paid hours start tomorrow at 09:00.");
	}

	/// <summary>
	/// Verifies that a later day is named by its weekday and a start of today as "today".
	/// </summary>
	[Fact]
	public void Line_OtherDays_ShouldNameThem()
	{
		MoveCarTextFormatter.Line(Start.AddDays(2), false, Now, English).Should().Be("Paid hours start Thursday at 09:00.");
		MoveCarTextFormatter.Line(Start, false, Start.AddHours(-2), English).Should().Be("Paid hours start today at 09:00.");
	}

	/// <summary>
	/// Verifies that an alert on the day before the start names its own day.
	/// </summary>
	[Fact]
	public void Line_AlertOnTheDayBefore_ShouldNameItsDay()
	{
		var justAfterMidnight = new DateTimeOffset(2026, 11, 16, 23, 15, 0, TimeSpan.Zero);

		MoveCarTextFormatter.Line(justAfterMidnight, true, Now, English).Should().Be("Paid hours start tomorrow at 00:15. We'll warn you today at 23:45.");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds an alert before <see cref="Start"/>.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <param name="street">The street.</param>
	/// <returns>The alert.</returns>
	private static MoveCarReminder Reminder(MoveCarKind kind, string street) => new(MoveCarPlan.FirstId, Start - MoveCarPlan.WarnBefore, Start, kind, street);
	#endregion
}
