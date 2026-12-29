using System.Globalization;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Expiry;

namespace ParkingTracker.Application.Tests.Features.Cards.Services.Expiry;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CardExpiryTextFormatter"/> in English, French and Dutch.
/// </summary>
public sealed class CardExpiryTextFormatterTests
{
	#region Tests
	/// <summary>
	/// Verifies both titles in each language: only the reminder of the last day says "today".
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="soon">The title before the last day.</param>
	/// <param name="today">The title on the last day.</param>
	[Theory]
	[InlineData("en", "Your resident card expires soon", "Your resident card expires today")]
	[InlineData("fr", "Votre carte de riverain expire bientôt", "Votre carte de riverain expire aujourd'hui")]
	[InlineData("nl", "Je bewonerskaart vervalt binnenkort", "Je bewonerskaart vervalt vandaag")]
	public void Title_ShouldFollowTheReminderAndTheLanguage(string language, string soon, string today)
	{
		var culture = CultureInfo.GetCultureInfo(language);

		CardExpiryTextFormatter.Title(CardExpiryPlan.MonthBeforeId, culture).Should().Be(soon);
		CardExpiryTextFormatter.Title(CardExpiryPlan.WeekBeforeId, culture).Should().Be(soon);
		CardExpiryTextFormatter.Title(CardExpiryPlan.LastDayId, culture).Should().Be(today);
	}

	/// <summary>
	/// Verifies that the alarm names the last valid day in the long date form of the language and is in the card group.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="start">How the text starts.</param>
	[Theory]
	[InlineData("en", "The last valid day of your resident card is ")]
	[InlineData("fr", "Le dernier jour de validité de votre carte de riverain est le ")]
	[InlineData("nl", "De laatste geldige dag van je bewonerskaart is ")]
	public void Alarms_ShouldNameTheDayInTheLanguage(string language, string start)
	{
		var culture = CultureInfo.GetCultureInfo(language);
		var day = new DateOnly(2027, 3, 31);
		var at = new DateTimeOffset(2027, 3, 31, 10, 0, 0, TimeSpan.FromHours(2));

		var alarm = CardExpiryTextFormatter.Alarms([new CardExpiryReminder(CardExpiryPlan.LastDayId, at, day)], culture).Single();

		alarm.Body.Should().StartWith(start + day.ToString("D", culture));
		alarm.Should().Be(new ReminderAlarm(CardExpiryPlan.LastDayId, at, alarm.Body, ReminderGroup.CardExpiry));
	}
	#endregion
}
