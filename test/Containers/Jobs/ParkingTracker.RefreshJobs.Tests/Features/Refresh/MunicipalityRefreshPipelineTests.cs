using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the daily refresh of the City of Brussels (architecture 5.6) through the real host, the recorded upstream and a
///              real database under the rights of <c>pt_jobs</c>: the zones, the spaces and the address points are published from
///              layers filtered on the server by the municipality, with no box; and a layer that fails fails only its own source.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class MunicipalityRefreshPipelineTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="MunicipalityRefreshPipelineTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public MunicipalityRefreshPipelineTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that a run with the recorded pages publishes the zones, the spaces and the address points of the City of Brussels.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithRecordedPages_ShouldPublishZonesSpacesAndAddressPointsAndSucceed()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithBruxelles());

		var result = await host.RunBruxellesAsync();

		result.IsSuccess.Should().BeTrue();
		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" IN ('Zones', 'Spaces', 'AddressPoints')")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM zone_surfaces")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM reserved_spaces")).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM address_points")).Should().Be(3);
		(await host.OutboxAsync("DatasetPublished")).Should().Be(3 + 5, "three datasets of the area and the five reference sets the start seeded");
	}

	/// <summary>
	/// Verifies that every request is a paged one filtered with the municipality on the server and carries no box.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_ShouldFilterEachLayerOnTheServerWithTheMunicipalityAndSendNoBox()
	{
		var upstream = new RecordedUpstreamHandler().WithBruxelles();
		await using var host = await PipelineHost.StartAsync(server, upstream);

		_ = await host.RunBruxellesAsync();

		var queries = upstream.Requested.Select(address => Uri.UnescapeDataString(address.Query)).ToList();
		queries.Should().NotBeEmpty().And.OnlyContain(query => !query.Contains("bbox=", StringComparison.Ordinal));
		queries.Where(query => query.Contains("regulation_zones", StringComparison.Ordinal)).Should().OnlyContain(query => query.Contains("cql_filter=mu_name_fr='BRUXELLES'", StringComparison.Ordinal));
		queries.Where(query => query.Contains("on_street", StringComparison.Ordinal)).Should().OnlyContain(query => query.Contains("cql_filter=muniscode='21004'", StringComparison.Ordinal));
		queries.Where(query => query.Contains("urbadm_adpt", StringComparison.Ordinal)).Should().OnlyContain(query => query.Contains("cql_filter=mu_id=7400", StringComparison.Ordinal));
		queries.Where(query => query.Contains("regulation_zones", StringComparison.Ordinal)).Select(query => query.Split("startIndex=")[1].Split('&')[0]).Should().Equal("0", "2", "3");
	}

	/// <summary>
	/// Verifies that a layer that fails fails only its own source, which keeps no dataset, while the others still publish.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenOneLayerFails_ShouldFailOnlyThatSource()
	{
		var upstream = new RecordedUpstreamHandler().WithBruxelles().Forget("spaces").Status("spaces", 0, HttpStatusCode.InternalServerError);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunBruxellesAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'Spaces'")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM zone_surfaces")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM address_points")).Should().Be(3);
	}

	/// <summary>
	/// Verifies that a source that does not belong to the area is refused: a municipality source for the region, a region source for a
	/// municipality, and a code that is not one of the 19 municipalities.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Create_WithASourceThatDoesNotBelongToTheArea_ShouldThrow()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		var downloads = host.Services.GetRequiredService<SourceDownloads>();

		var regionWithZones = () => downloads.CreateAsync("region", SourceKind.Zones, CancellationToken.None);
		var cityWithRules = () => downloads.CreateAsync("bruxelles", SourceKind.Rules, CancellationToken.None);
		var unknownArea = () => downloads.CreateAsync("atlantis", SourceKind.Zones, CancellationToken.None);

		_ = await regionWithZones.Should().ThrowAsync<ArgumentOutOfRangeException>();
		_ = await cityWithRules.Should().ThrowAsync<ArgumentOutOfRangeException>();
		_ = await unknownArea.Should().ThrowAsync<ArgumentOutOfRangeException>();
	}
	#endregion
}
