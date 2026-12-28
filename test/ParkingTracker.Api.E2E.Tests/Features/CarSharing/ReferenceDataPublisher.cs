using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.TestDoubles;

namespace ParkingTracker.Api.E2E.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Publishes the reference data the phone's tests use, so that the server's engine reads the same as the phone's.
/// </summary>
public static class ReferenceDataPublisher
{
	#region Public Methods
	/// <summary>
	/// Publishes the municipalities, the City's sectors and the tolerance sectors.
	/// </summary>
	/// <param name="seeder">The seeder of the database.</param>
	/// <param name="verifiedAt">When the data was verified.</param>
	/// <returns>A task that completes when the data is published.</returns>
	public static async Task PublishAsync(ParkingDataSeeder seeder, DateTimeOffset verifiedAt)
	{
		var data = (await new SeedReferenceData().GetReferenceDataAsync().ConfigureAwait(false)).Value;
		await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.Municipalities, verifiedAt, (stager, id) => stager.StageMunicipalitiesAsync(id, Stream(data.Municipalities))).ConfigureAwait(false);
		await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.CitySectors, verifiedAt, (stager, id) => stager.StageCitySectorsAsync(id, Stream(data.CitySectors))).ConfigureAwait(false);
		await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.ToleranceSectors, verifiedAt, (stager, id) => stager.StageToleranceSectorsAsync(id, Stream(data.ToleranceSectors))).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives rows as a stream.
	/// </summary>
	/// <typeparam name="T">The row.</typeparam>
	/// <param name="rows">The rows.</param>
	/// <returns>The stream.</returns>
	private static async IAsyncEnumerable<T> Stream<T>(IEnumerable<T> rows)
	{
		foreach (var row in rows)
		{
			yield return row;
		}

		await Task.CompletedTask.ConfigureAwait(false);
	}
	#endregion
}
