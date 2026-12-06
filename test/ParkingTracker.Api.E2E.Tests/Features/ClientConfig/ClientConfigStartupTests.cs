using Microsoft.Extensions.Options;

namespace ParkingTracker.Api.E2E.Tests.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests that the API refuses to start with client settings the phone could not use: an unknown data source mode, an
///              unparseable version and a minimum version above the latest one. The messages name the configuration key. The tests
///              need no database.
/// </summary>
public sealed class ClientConfigStartupTests
{
	#region Constants
	/// <summary>
	/// A connection string to a port nothing listens on; these tests never reach the database.
	/// </summary>
	private const string UnreachableConnection = "Host=127.0.0.1;Port=1;Database=parking;Username=u;Password=p;Timeout=2";
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that Production refuses a mode the server does not know.
	/// </summary>
	/// <param name="key">The setting that holds the bad mode.</param>
	[Theory]
	[InlineData("ClientConfig:DataSourceMode")]
	[InlineData("ClientConfig:OwnerDataSourceMode")]
	public void Start_ProductionWithAnUnknownMode_ShouldFailNamingTheKey(string key)
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal) { [key] = "Sometimes" };
		var act = () => FailedStart.Start(() => new ApiFactory("Production", UnreachableConnection, settings: settings));

		act.Should().Throw<OptionsValidationException>().WithMessage($"*{key}*");
	}

	/// <summary>
	/// Verifies that Production refuses a minimum version above the latest one.
	/// </summary>
	[Fact]
	public void Start_ProductionWithAMinimumAboveTheLatest_ShouldFail()
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal) { ["ClientConfig:MinimumAppVersion"] = "9.0.0" };
		var act = () => FailedStart.Start(() => new ApiFactory("Production", UnreachableConnection, settings: settings));

		act.Should().Throw<OptionsValidationException>().WithMessage("*ClientConfig:MinimumAppVersion must not be above*");
	}

	/// <summary>
	/// Verifies that Production refuses a version that is not three numbers.
	/// </summary>
	/// <param name="version">The bad version.</param>
	[Theory]
	[InlineData("soon")]
	[InlineData("1.0")]
	[InlineData("1.0.2.3")]
	public void Start_ProductionWithAnUnparseableLatestVersion_ShouldFail(string version)
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal) { ["ClientConfig:LatestAppVersion"] = version };
		var act = () => FailedStart.Start(() => new ApiFactory("Production", UnreachableConnection, settings: settings));

		act.Should().Throw<OptionsValidationException>().WithMessage("*ClientConfig:LatestAppVersion*");
	}
	#endregion
}
