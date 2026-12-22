using System.Net;
using System.Net.Http.Json;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Contracts.Features.Health;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.Health;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the anonymous <c>GET /health/data</c> endpoint on a real database, as the role <c>pt_api</c>:
///              503 when nothing was published or one required dataset is missing, 200 when every required dataset of every area
///              is Fresh, and a body that carries the status per area and source and no moments.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class DataHealthEndpointTests
{
	#region Static Instances
	/// <summary>
	/// The options that read the body the way the API writes it.
	/// </summary>
	private static readonly System.Text.Json.JsonSerializerOptions WebOptions = new(System.Text.Json.JsonSerializerDefaults.Web);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DataHealthEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public DataHealthEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a database without an area answers 503 with no area.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetDataHealth_NoArea_ShouldAnswer503Degraded()
	{
		await using var harness = await SignInHarness.StartAsync(server);

		var response = await harness.Client.GetAsync(new Uri("/health/data", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		var body = (await response.Content.ReadFromJsonAsync<DataHealthResponse>())!;
		body.Status.Should().Be("Degraded");
		body.Areas.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an area with one required dataset missing answers 503, and names the missing one without a moment.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetDataHealth_OneRequiredDatasetMissing_ShouldAnswer503AndNameIt()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await PublishRegionAsync(harness, withWorks: false);

		var response = await harness.Client.GetAsync(new Uri("/health/data", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		var text = await response.Content.ReadAsStringAsync();
		text.Should().NotContain("verifiedAt", "the body carries no timing");
		var body = System.Text.Json.JsonSerializer.Deserialize<DataHealthResponse>(text, WebOptions);
		var sources = body!.Areas.Should().ContainSingle(area => area.AreaCode == AreaCode.RegionValue).Subject.Sources;
		sources.Should().ContainSingle(source => source.Source == nameof(SourceKind.Works)).Which.Status.Should().Be("Missing");
		sources.Where(source => !string.Equals(source.Source, nameof(SourceKind.Works), StringComparison.Ordinal)).Should().OnlyContain(source => source.Status == "Fresh");
	}

	/// <summary>
	/// Verifies that every required dataset Fresh answers 200 Healthy, to an anonymous caller.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetDataHealth_EveryRequiredDatasetFresh_ShouldAnswer200Healthy()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await PublishRegionAsync(harness, withWorks: true);

		var response = await harness.Client.GetAsync(new Uri("/health/data", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		var body = (await response.Content.ReadFromJsonAsync<DataHealthResponse>())!;
		body.Status.Should().Be("Healthy");
		body.Areas.Single().Sources.Should().OnlyContain(source => source.Status == "Fresh");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Publishes the sources the region needs, with or without the works.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="withWorks">Whether to publish the works too.</param>
	/// <returns>A task that completes when the datasets are published.</returns>
	private static async Task PublishRegionAsync(SignInHarness harness, bool withWorks)
	{
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			var now = DateTimeOffset.UtcNow;
			await seeder.PublishRulesAsync(now).ConfigureAwait(false);
			await seeder.PublishMapLayersAsync(now).ConfigureAwait(false);
			await seeder.PublishOutlinesAsync(now, "bruxelles").ConfigureAwait(false);
			await seeder.PublishMaillesAsync(AreaCode.RegionValue, now).ConfigureAwait(false);
			await seeder.PublishCitySectorsAsync(now).ConfigureAwait(false);
			await seeder.PublishVehicleModelsAsync(now).ConfigureAwait(false);
			if (withWorks)
			{
				await seeder.PublishWorksAsync(now).ConfigureAwait(false);
			}
		}
	}
	#endregion
}
