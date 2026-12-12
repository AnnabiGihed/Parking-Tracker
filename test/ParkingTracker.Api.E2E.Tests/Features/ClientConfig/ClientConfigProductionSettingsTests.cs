using Microsoft.Extensions.Configuration;
using ParkingTracker.ApiService.Features.ClientConfig;

namespace ParkingTracker.Api.E2E.Tests.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the client settings that ship in <c>appsettings.Production.json</c> for the release of ADR-0043: the data source mode
///              is <c>Api</c> for every account, and the minimum app version is the next one, dated and valid, with the minimum answered
///              until then. The file is read from the repository, so a wrong edit fails here and not at the start of the server.
/// </summary>
public sealed class ClientConfigProductionSettingsTests
{
	#region Constants
	/// <summary>
	/// The path of the file from the root of the repository.
	/// </summary>
	private const string RelativePath = "src/Containers/API/ParkingTracker.ApiService/appsettings.Production.json";
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that every account reads the API, with no upstream fallback.
	/// </summary>
	[Fact]
	public void ProductionSettings_ShouldServeTheApiToEveryAccount()
	{
		var options = Read();

		options.DataSourceMode.Should().Be(ClientConfigOptions.Api);
		options.OwnerDataSourceMode.Should().Be(ClientConfigOptions.Api);
	}

	/// <summary>
	/// Verifies that the minimum is dated, valid for the validator, and applies from its day only.
	/// </summary>
	[Fact]
	public void ProductionSettings_ShouldHoldAValidDatedMinimum()
	{
		var options = Read();

		new ClientConfigOptionsValidator().Validate(null, options).Succeeded.Should().BeTrue();
		options.MinimumAppVersionEffectiveOn.Should().NotBeNull();
		var before = new DateTimeOffset(options.MinimumAppVersionEffectiveOn.Value.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
		options.MinimumAppVersionAt(before).Should().Be(options.PreviousMinimumAppVersion);
		options.MinimumAppVersionAt(before.AddDays(1)).Should().Be(options.MinimumAppVersion);
		new Version(options.MinimumAppVersion).Should().BeGreaterThan(new Version(options.PreviousMinimumAppVersion));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the settings of the Production file.
	/// </summary>
	/// <returns>The bound settings.</returns>
	private static ClientConfigOptions Read()
	{
		var root = new DirectoryInfo(AppContext.BaseDirectory);
		while (root is not null && !File.Exists(Path.Combine(root.FullName, RelativePath)))
		{
			root = root.Parent;
		}

		root.Should().NotBeNull("the repository holds " + RelativePath);
		var configuration = new ConfigurationBuilder().AddJsonFile(Path.Combine(root.FullName, RelativePath)).Build();
		return configuration.GetSection(ClientConfigOptions.SectionName).Get<ClientConfigOptions>()!;
	}
	#endregion
}
