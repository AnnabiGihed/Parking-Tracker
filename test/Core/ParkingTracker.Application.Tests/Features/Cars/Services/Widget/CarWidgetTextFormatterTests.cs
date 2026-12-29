using System.Globalization;
using ParkingTracker.Application.Features.Cars.Services.Widget;

namespace ParkingTracker.Application.Tests.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarWidgetTextFormatter"/>: the words of every state and status in the three languages and
///              the time lines.
/// </summary>
public sealed class CarWidgetTextFormatterTests
{
	#region Static Instances
	/// <summary>
	/// Saturday 14 November 2026, 12:00 in Brussels.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 14, 11, 0, 0, TimeSpan.Zero);
	#endregion

	#region Text Tests
	/// <summary>
	/// Verifies that every state and status has words in every language.
	/// </summary>
	/// <param name="language">The language.</param>
	[Theory]
	[InlineData("en")]
	[InlineData("fr")]
	[InlineData("nl")]
	public void Format_EveryStateAndStatus_ShouldHaveWords(string language)
	{
		var culture = CultureInfo.GetCultureInfo(language);
		var contents = Enum.GetValues<CarWidgetState>().Where(state => state != CarWidgetState.Parked).Select(state => new CarWidgetContent(state))
			.Concat(Enum.GetValues<CarWidgetStatus>().Select(status => new CarWidgetContent(CarWidgetState.Parked, Status: status)));

		var texts = contents.Select(content => CarWidgetTextFormatter.Format(content, Now, culture).Status).ToList();

		texts.Should().OnlyHaveUniqueItems().And.NotContain(string.Empty);
	}

	/// <summary>
	/// Verifies the message of the states without a car in the three languages.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="state">The state.</param>
	/// <param name="expected">The message.</param>
	[Theory]
	[InlineData("en", CarWidgetState.SignedOut, "Sign in to see your car")]
	[InlineData("en", CarWidgetState.NoCar, "No parked car")]
	[InlineData("en", CarWidgetState.Unavailable, "Open the app to check")]
	[InlineData("fr", CarWidgetState.NoCar, "Aucune voiture garée")]
	[InlineData("nl", CarWidgetState.NoCar, "Geen geparkeerde auto")]
	public void Format_State_ShouldSayIt(string language, CarWidgetState state, string expected)
	{
		CarWidgetTextFormatter.Format(new CarWidgetContent(state), Now, CultureInfo.GetCultureInfo(language)).Status.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a time of today has no weekday and a time of another day has one, in Brussels time.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="kind">The time line.</param>
	/// <param name="at">The moment, in universal time.</param>
	/// <param name="expected">The line.</param>
	[Theory]
	[InlineData("en", CarWidgetTimeKind.TimerUntil, "2026-11-14T13:30:00Z", "Timer until 14:30")]
	[InlineData("en", CarWidgetTimeKind.PaidHoursStart, "2026-11-16T08:00:00Z", "Paid hours start Monday 09:00")]
	[InlineData("fr", CarWidgetTimeKind.PaidHoursStart, "2026-11-16T08:00:00Z", "Payant à partir de lundi 09:00")]
	[InlineData("nl", CarWidgetTimeKind.PaidHoursStart, "2026-11-16T08:00:00Z", "Betalend vanaf maandag 09:00")]
	[InlineData("nl", CarWidgetTimeKind.TimerUntil, "2026-11-14T13:30:00Z", "Timer tot 14:30")]
	public void Format_TimeLine_ShouldUseTheClockOfBrussels(string language, CarWidgetTimeKind kind, string at, string expected)
	{
		var content = new CarWidgetContent(CarWidgetState.Parked, TimeKind: kind, TimeAt: DateTimeOffset.Parse(at, CultureInfo.InvariantCulture));

		CarWidgetTextFormatter.Format(content, Now, CultureInfo.GetCultureInfo(language)).Time.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the description for a screen reader says everything, and leaves out what is unknown.
	/// </summary>
	[Fact]
	public void Format_Description_ShouldSayEverything()
	{
		var english = CultureInfo.GetCultureInfo("en");

		CarWidgetTextFormatter.Format(new CarWidgetContent(CarWidgetState.Parked, "Rue des Tilleuls Bleus", CarWidgetStatus.Pay), Now, english)
			.Description.Should().Be("Your car. Rue des Tilleuls Bleus. You have to pay");
		CarWidgetTextFormatter.Format(new CarWidgetContent(CarWidgetState.NoCar), Now, english).Description.Should().Be("Your car. No parked car");
	}
	#endregion
}
