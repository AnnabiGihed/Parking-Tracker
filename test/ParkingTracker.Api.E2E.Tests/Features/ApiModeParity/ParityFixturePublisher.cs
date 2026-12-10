using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Api.E2E.Tests.Features.ApiModeParity;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Publishes the rows of a recorded scenario the way the refresh jobs do (a staged snapshot, a COPY of its rows and the
///              publication on the coverage area), one snapshot per source, all verified at the recorded moment. The street
///              data and the City documents go to the area of the City of Brussels, the pilot municipality; the rules, works,
///              car parks and charging points go to the region. The region also gets the outlines, test data in which the area of the
///              City of Brussels covers the whole envelope of Brussels, so every recorded box touches that area, as it did before the
///              outlines existed.
/// </summary>
internal static class ParityFixturePublisher
{
	#region Public Methods
	/// <summary>
	/// Publishes every source the scenario has rows for.
	/// </summary>
	/// <param name="seeder">The publisher on the owner connection of the test database.</param>
	/// <param name="data">The rows of the scenario.</param>
	/// <param name="verifiedAt">When the datasets count as verified: the recorded clock of the scenario.</param>
	/// <returns>A task that completes when the datasets are published.</returns>
	public static async Task PublishAsync(ParkingDataSeeder seeder, ParityFixtureData data, DateTimeOffset verifiedAt)
	{
		ArgumentNullException.ThrowIfNull(seeder);
		ArgumentNullException.ThrowIfNull(data);
		const string city = CoverageArea.CityOfBrusselsCode;
		const string region = AreaCode.RegionValue;
		await seeder.PublishOutlinesAsync(verifiedAt, city).ConfigureAwait(false);
		if (data.Zones is { } zones)
		{
			await seeder.PublishAsync(city, SourceKind.Zones, verifiedAt, (stager, id) => stager.StageZoneSurfacesAsync(id, Stream(zones))).ConfigureAwait(false);
		}

		if (data.Spaces is { } spaces)
		{
			await seeder.PublishAsync(city, SourceKind.Spaces, verifiedAt, (stager, id) => stager.StageReservedSpacesAsync(id, Stream(spaces))).ConfigureAwait(false);
		}

		if (data.Mailles is { } mailles)
		{
			await seeder.PublishAsync(region, SourceKind.Mailles, verifiedAt, (stager, id) => stager.StageSectorMaillesAsync(id, Stream(mailles))).ConfigureAwait(false);
		}

		if (data.AddressPoints is { } addresses)
		{
			await seeder.PublishAsync(city, SourceKind.AddressPoints, verifiedAt, (stager, id) => stager.StageAddressPointsAsync(id, Stream(addresses))).ConfigureAwait(false);
		}

		if (data.Documents is { } documents)
		{
			await seeder.PublishAsync(city, SourceKind.CityDocuments, verifiedAt, (stager, id) => stager.StageOfficialDocumentsAsync(id, Stream(documents))).ConfigureAwait(false);
		}

		if (data.Rules is { } rules)
		{
			await seeder.PublishAsync(region, SourceKind.Rules, verifiedAt, (stager, id) => stager.StageParkingRulesAsync(id, Stream(rules))).ConfigureAwait(false);
		}

		if (data.Works is { } works)
		{
			await seeder.PublishAsync(region, SourceKind.Works, verifiedAt, (stager, id) => stager.StageWorksAsync(id, Stream(works))).ConfigureAwait(false);
		}

		if (data.CarParks is { } carParks)
		{
			await seeder.PublishAsync(region, SourceKind.CarParks, verifiedAt, (stager, id) => stager.StageCarParksAsync(id, Stream(carParks))).ConfigureAwait(false);
		}

		if (data.Chargers is { } chargers)
		{
			await seeder.PublishAsync(region, SourceKind.Chargers, verifiedAt, (stager, id) => stager.StageChargingPointsAsync(id, Stream(chargers))).ConfigureAwait(false);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Streams rows one at a time, yielding to the scheduler now and then, as a paged fetch would.
	/// </summary>
	/// <typeparam name="T">The row type.</typeparam>
	/// <param name="rows">The rows.</param>
	/// <returns>The stream.</returns>
	private static async IAsyncEnumerable<T> Stream<T>(IReadOnlyList<T> rows)
	{
		for (var index = 0; index < rows.Count; index++)
		{
			if (index % 500 == 0)
			{
				await Task.Yield();
			}

			yield return rows[index];
		}
	}
	#endregion
}
