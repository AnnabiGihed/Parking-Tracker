using System.Text.Json;
using ParkingTracker.ApiService.Features.ReferenceData;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.TestDoubles;

namespace ParkingTracker.Api.E2E.Tests.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps <c>test/fixtures/reference-data/reference-data.json</c> equal to the answer of <c>GET /api/v1/reference-data</c> for the seed
///              files. The emulator test hands that file to the phone through <c>ptTest.seedReferenceData</c>, because its dummy session cannot ask the
///              server. Set <c>PT_UPDATE_FIXTURES=1</c> to write the file again (it is never written otherwise) after the seed files or the answer change.
/// </summary>
public sealed class ReferenceDataFixtureTests
{
	#region Constants
	/// <summary>
	/// The options of the answer of the API.
	/// </summary>
	private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

	/// <summary>
	/// The moment every list is said to be published at.
	/// </summary>
	private static readonly DateTime PublishedAt = new(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc);
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the committed fixture is the answer of the endpoint for the seed files.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Fixture_ShouldEqualTheAnswerForTheSeedFiles()
	{
		var data = (await new SeedReferenceData().GetReferenceDataAsync()).Value;
		var published = new List<FreshnessEntry>
		{
			new(AreaCode.Region, SourceKind.Municipalities, PublishedAt, FreshnessStatus.Fresh),
			new(AreaCode.Region, SourceKind.CitySectors, PublishedAt, FreshnessStatus.Fresh),
			new(AreaCode.Region, SourceKind.ToleranceSectors, PublishedAt, FreshnessStatus.Fresh),
			new(AreaCode.Region, SourceKind.VehicleMakes, PublishedAt, FreshnessStatus.Fresh),
			new(AreaCode.Region, SourceKind.LowEmissionZoneRules, PublishedAt, FreshnessStatus.Fresh),
		};
		var expected = JsonSerializer.Serialize(ReferenceDataMapper.ToResponse(data, published), Options);
		var path = Path.Combine(RepositoryRoot(), "test", "fixtures", "reference-data", "reference-data.json");

		if (string.Equals(Environment.GetEnvironmentVariable("PT_UPDATE_FIXTURES"), "1", StringComparison.Ordinal))
		{
			await File.WriteAllTextAsync(path, expected);
		}

		File.Exists(path).Should().BeTrue("the fixture is committed; write it with PT_UPDATE_FIXTURES=1");
		(await File.ReadAllTextAsync(path)).Should().Be(expected);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds the root of the repository from the folder of the test assembly.
	/// </summary>
	/// <returns>The path of the root.</returns>
	private static string RepositoryRoot()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ParkingTracker.slnx")))
		{
			directory = directory.Parent;
		}

		return directory?.FullName ?? throw new InvalidOperationException("The root of the repository was not found.");
	}
	#endregion
}
