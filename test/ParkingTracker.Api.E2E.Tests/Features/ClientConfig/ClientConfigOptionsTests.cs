using ParkingTracker.ApiService.Features.ClientConfig;

namespace ParkingTracker.Api.E2E.Tests.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the dated minimum app version of <see cref="ClientConfigOptions"/> (ADR-0043 section 7): without a date the
///              minimum applies at once; with a date the previous minimum is answered until that day (UTC) and the new one from its first moment.
/// </summary>
public sealed class ClientConfigOptionsTests
{
	#region Tests
	/// <summary>
	/// Verifies that a minimum without a date applies at once.
	/// </summary>
	[Fact]
	public void MinimumAppVersionAt_WithoutADate_ShouldAnswerTheMinimum()
	{
		var options = new ClientConfigOptions { PreviousMinimumAppVersion = "1.0.0", MinimumAppVersion = "1.0.203" };

		options.MinimumAppVersionAt(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)).Should().Be("1.0.203");
	}

	/// <summary>
	/// Verifies that the previous minimum is answered until the day before the date and the new minimum from the first moment of the date.
	/// </summary>
	/// <param name="day">The day of the clock.</param>
	/// <param name="hour">The hour of the clock, UTC.</param>
	/// <param name="expected">The minimum expected.</param>
	[Theory]
	[InlineData(24, 23, "1.0.0")]
	[InlineData(25, 0, "1.0.203")]
	[InlineData(26, 12, "1.0.203")]
	public void MinimumAppVersionAt_WithADate_ShouldSwitchOnItsFirstMoment(int day, int hour, string expected)
	{
		var options = new ClientConfigOptions { PreviousMinimumAppVersion = "1.0.0", MinimumAppVersion = "1.0.203", MinimumAppVersionEffectiveOn = new DateOnly(2026, 12, 25) };

		options.MinimumAppVersionAt(new DateTimeOffset(2026, 12, day, hour, 0, 0, TimeSpan.Zero)).Should().Be(expected);
	}
	#endregion
}
