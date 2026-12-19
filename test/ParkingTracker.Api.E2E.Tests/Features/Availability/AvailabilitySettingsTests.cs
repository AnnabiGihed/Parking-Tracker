using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ParkingTracker.ApiService.Features.Availability;
using ParkingTracker.ApiService.Features.ClientConfig;

namespace ParkingTracker.Api.E2E.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="AvailabilitySettings"/> (ADR-0045 section 6): the kill switch comes from the availability settings and
///              the minimum app version is the one the client configuration serves today, including its dated change.
/// </summary>
public sealed class AvailabilitySettingsTests
{
	#region Tests
	/// <summary>
	/// Verifies that the minimum is the one of the client configuration, and the kill switch the one of the availability settings.
	/// </summary>
	[Fact]
	public void Settings_ShouldReadTheKillSwitchAndTheClientConfigurationMinimum()
	{
		var settings = Create(new ClientConfigOptions { MinimumAppVersion = "1.0.203" }, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), enabled: true);

		settings.Enabled.Should().BeTrue();
		settings.MinimumAppVersion.Should().Be(new Version(1, 0, 203));
	}

	/// <summary>
	/// Verifies that the previous minimum counts until the day before the date and the new one from its first moment, as <c>GET /client-config</c> serves them.
	/// </summary>
	/// <param name="day">The day of the clock.</param>
	/// <param name="hour">The hour of the clock, UTC.</param>
	/// <param name="expected">The minimum expected.</param>
	[Theory]
	[InlineData(24, 23, "1.0.0")]
	[InlineData(25, 0, "1.0.203")]
	public void MinimumAppVersion_WithADatedChange_ShouldFollowTheClientConfiguration(int day, int hour, string expected)
	{
		var clientConfig = new ClientConfigOptions { PreviousMinimumAppVersion = "1.0.0", MinimumAppVersion = "1.0.203", MinimumAppVersionEffectiveOn = new DateOnly(2026, 12, 25) };

		Create(clientConfig, new DateTimeOffset(2026, 12, day, hour, 0, 0, TimeSpan.Zero), enabled: false).MinimumAppVersion.Should().Be(Version.Parse(expected));
	}

	/// <summary>
	/// Verifies that a missing option or clock is refused.
	/// </summary>
	[Fact]
	public void Constructor_MissingArgument_ShouldBeRefused()
	{
		var availability = Options.Create(new AvailabilityOptions());
		var clientConfig = Options.Create(new ClientConfigOptions());
		var clock = new FakeTimeProvider();

		((Func<object>)(() => new AvailabilitySettings(null!, clientConfig, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new AvailabilitySettings(availability, null!, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new AvailabilitySettings(availability, clientConfig, null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the settings on a clock.
	/// </summary>
	/// <param name="clientConfig">The client settings.</param>
	/// <param name="now">The moment of the clock.</param>
	/// <param name="enabled">The kill switch.</param>
	/// <returns>The settings.</returns>
	private static AvailabilitySettings Create(ClientConfigOptions clientConfig, DateTimeOffset now, bool enabled)
	{
		return new AvailabilitySettings(Options.Create(new AvailabilityOptions { Enabled = enabled }), Options.Create(clientConfig), new FakeTimeProvider(now));
	}
	#endregion
}
