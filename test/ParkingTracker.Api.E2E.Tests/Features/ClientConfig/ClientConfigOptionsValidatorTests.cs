using ParkingTracker.ApiService.Features.ClientConfig;

namespace ParkingTracker.Api.E2E.Tests.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="ClientConfigOptionsValidator"/>: the defaults and the three modes pass; an unknown or blank
///              mode, a version that is not three numbers and a minimum above the latest version fail, and every failure names its key.
/// </summary>
public sealed class ClientConfigOptionsValidatorTests
{
	#region Tests
	/// <summary>
	/// Verifies that the defaults are valid.
	/// </summary>
	[Fact]
	public void Validate_Defaults_ShouldSucceed()
	{
		new ClientConfigOptionsValidator().Validate(null, new ClientConfigOptions()).Succeeded.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that each of the three modes is accepted for both settings, and that a minimum equal to the latest version is fine.
	/// </summary>
	/// <param name="mode">The mode.</param>
	[Theory]
	[InlineData("Upstream")]
	[InlineData("ApiWithUpstreamFallback")]
	[InlineData("Api")]
	public void Validate_KnownMode_ShouldSucceed(string mode)
	{
		var options = new ClientConfigOptions { DataSourceMode = mode, OwnerDataSourceMode = mode, MinimumAppVersion = "1.0.202", LatestAppVersion = "1.0.202" };

		new ClientConfigOptionsValidator().Validate(null, options).Succeeded.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an unknown, differently cased or blank mode fails and names the setting.
	/// </summary>
	/// <param name="mode">The bad mode.</param>
	[Theory]
	[InlineData("Sometimes")]
	[InlineData("upstream")]
	[InlineData("")]
	[InlineData(" ")]
	public void Validate_UnknownMode_ShouldFailNamingBothSettings(string mode)
	{
		var options = new ClientConfigOptions { DataSourceMode = mode, OwnerDataSourceMode = mode };

		var result = new ClientConfigOptionsValidator().Validate(null, options);

		result.Failed.Should().BeTrue();
		result.Failures.Should().Contain(failure => failure.Contains("ClientConfig:DataSourceMode", StringComparison.Ordinal));
		result.Failures.Should().Contain(failure => failure.Contains("ClientConfig:OwnerDataSourceMode", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a version that is not major.minor.build fails.
	/// </summary>
	/// <param name="version">The bad version.</param>
	[Theory]
	[InlineData("")]
	[InlineData("soon")]
	[InlineData("1")]
	[InlineData("1.0")]
	[InlineData("1.0.2.3")]
	[InlineData("-1.0.0")]
	public void Validate_UnparseableVersion_ShouldFailNamingBothSettings(string version)
	{
		var options = new ClientConfigOptions { MinimumAppVersion = version, LatestAppVersion = version };

		var result = new ClientConfigOptionsValidator().Validate(null, options);

		result.Failed.Should().BeTrue();
		result.Failures.Should().Contain(failure => failure.Contains("ClientConfig:MinimumAppVersion", StringComparison.Ordinal));
		result.Failures.Should().Contain(failure => failure.Contains("ClientConfig:LatestAppVersion", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a minimum above the latest version fails, comparing numbers and not text.
	/// </summary>
	/// <param name="minimum">The minimum version.</param>
	/// <param name="latest">The latest version.</param>
	[Theory]
	[InlineData("1.0.203", "1.0.202")]
	[InlineData("1.0.10", "1.0.9")]
	[InlineData("2.0.0", "1.9.99")]
	public void Validate_MinimumAboveLatest_ShouldFail(string minimum, string latest)
	{
		var options = new ClientConfigOptions { MinimumAppVersion = minimum, LatestAppVersion = latest };

		var result = new ClientConfigOptionsValidator().Validate(null, options);

		result.Failed.Should().BeTrue();
		result.Failures.Should().ContainSingle().Which.Should().Contain("must not be above");
	}
	#endregion

	#region Dated Minimum Tests
	/// <summary>
	/// Verifies that a dated minimum above the previous one is accepted, with the pair of the release of ADR-0043.
	/// </summary>
	[Fact]
	public void Validate_DatedMinimumAbovePrevious_ShouldSucceed()
	{
		var options = new ClientConfigOptions
		{
			PreviousMinimumAppVersion = "1.0.0",
			MinimumAppVersion = "1.0.203",
			MinimumAppVersionEffectiveOn = new DateOnly(2026, 12, 25),
			LatestAppVersion = "1.0.203",
		};

		new ClientConfigOptionsValidator().Validate(null, options).Succeeded.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a date without a version above the previous minimum is refused, because it would take effect on nothing.
	/// </summary>
	/// <param name="minimum">The minimum version.</param>
	[Theory]
	[InlineData("0.0.0")]
	[InlineData("1.0.0")]
	public void Validate_DateWithoutANewerVersion_ShouldFailNamingTheDate(string minimum)
	{
		var options = new ClientConfigOptions
		{
			PreviousMinimumAppVersion = "1.0.0",
			MinimumAppVersion = minimum,
			MinimumAppVersionEffectiveOn = new DateOnly(2026, 12, 25),
			LatestAppVersion = "1.0.203",
		};

		var result = new ClientConfigOptionsValidator().Validate(null, options);

		result.Failed.Should().BeTrue();
		result.Failures.Should().Contain(failure => failure.Contains("ClientConfig:MinimumAppVersionEffectiveOn", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a previous minimum above the minimum is refused.
	/// </summary>
	[Fact]
	public void Validate_PreviousAboveMinimum_ShouldFail()
	{
		var options = new ClientConfigOptions { PreviousMinimumAppVersion = "1.0.9", MinimumAppVersion = "1.0.5", LatestAppVersion = "1.0.9" };

		var result = new ClientConfigOptionsValidator().Validate(null, options);

		result.Failures.Should().ContainSingle().Which.Should().Contain("PreviousMinimumAppVersion must not be above");
	}

	/// <summary>
	/// Verifies that a previous minimum that is not a version is refused and names its key.
	/// </summary>
	[Fact]
	public void Validate_UnparseablePreviousMinimum_ShouldFailNamingTheKey()
	{
		var options = new ClientConfigOptions { PreviousMinimumAppVersion = "soon" };

		var result = new ClientConfigOptionsValidator().Validate(null, options);

		result.Failures.Should().Contain(failure => failure.Contains("ClientConfig:PreviousMinimumAppVersion", StringComparison.Ordinal));
	}
	#endregion
}
