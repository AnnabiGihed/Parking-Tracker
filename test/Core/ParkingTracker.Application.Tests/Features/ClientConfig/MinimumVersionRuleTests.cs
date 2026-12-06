using ParkingTracker.Application.Features.ClientConfig.Services;

namespace ParkingTracker.Application.Tests.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="MinimumVersionRule"/>: which minimum versions are believed, and the comparison with the app's version.
/// </summary>
public sealed class MinimumVersionRuleTests
{
	#region Accept Tests
	/// <summary>
	/// Verifies that a minimum that is a version, up to one major version above the app, is accepted.
	/// </summary>
	/// <param name="text">The text of the minimum.</param>
	/// <param name="expected">The expected version.</param>
	[Theory]
	[InlineData("1.0.0", "1.0.0")]
	[InlineData(" 1.4 ", "1.4")]
	[InlineData("2.9.9", "2.9.9")]
	[InlineData("0.0.0", "0.0.0")]
	public void TryAccept_WithAUsableMinimum_ShouldReturnIt(string text, string expected)
	{
		MinimumVersionRule.TryAccept(text, new Version(1, 2, 0)).Should().Be(Version.Parse(expected));
	}

	/// <summary>
	/// Verifies that text that is not a version, or a minimum two major versions above the app, is refused.
	/// </summary>
	/// <param name="text">The text of the minimum.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("banana")]
	[InlineData("1")]
	[InlineData("3.0.0")]
	[InlineData("99.0.0")]
	public void TryAccept_WithAnUnusableMinimum_ShouldReturnNull(string? text)
	{
		MinimumVersionRule.TryAccept(text, new Version(1, 2, 0)).Should().BeNull();
	}
	#endregion

	#region Compare Tests
	/// <summary>
	/// Verifies the comparison, with a missing third part counting as zero.
	/// </summary>
	/// <param name="app">The version of the app.</param>
	/// <param name="minimum">The minimum.</param>
	/// <param name="expected">Whether an update is required.</param>
	[Theory]
	[InlineData("1.2.0", "1.2.1", true)]
	[InlineData("1.2.0", "1.2", false)]
	[InlineData("1.2", "1.2.0", false)]
	[InlineData("1.2.0", "1.10.0", true)]
	[InlineData("1.2.0", "1.1.9", false)]
	[InlineData("1.2.0.5", "1.2.0", false)]
	public void IsUpdateRequired_ShouldCompareThreeParts(string app, string minimum, bool expected)
	{
		MinimumVersionRule.IsUpdateRequired(Version.Parse(app), Version.Parse(minimum)).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a version is shown with three parts and that the guards reject missing arguments.
	/// </summary>
	[Fact]
	public void Format_ShouldShowThreeParts_AndTheGuardsShouldReject()
	{
		MinimumVersionRule.Format(new Version(1, 2)).Should().Be("1.2.0");
		MinimumVersionRule.Format(new Version(1, 2, 3, 4)).Should().Be("1.2.3");
		var noFormat = () => MinimumVersionRule.Format(null!); // null on purpose: proves the guard clause rejects it
		var noApp = () => MinimumVersionRule.IsUpdateRequired(null!, new Version(1, 0)); // null on purpose: proves the guard clause rejects it
		var noMinimum = () => MinimumVersionRule.IsUpdateRequired(new Version(1, 0), null!); // null on purpose: proves the guard clause rejects it
		var noAccept = () => MinimumVersionRule.TryAccept("1.0", null!); // null on purpose: proves the guard clause rejects it
		noFormat.Should().Throw<ArgumentNullException>();
		noApp.Should().Throw<ArgumentNullException>();
		noMinimum.Should().Throw<ArgumentNullException>();
		noAccept.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
