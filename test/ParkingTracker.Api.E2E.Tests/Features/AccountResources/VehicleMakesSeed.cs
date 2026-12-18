using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Api.E2E.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Publishes the vehicle makes of the reference data into the database of a harness (ADR-0042). The server refuses a vehicle
///              whose make is not a published one, so a test that saves a vehicle publishes the makes it uses first, as the seeder of
///              the jobs host does on a real start.
/// </summary>
internal static class VehicleMakesSeed
{
	#region Public Methods
	/// <summary>
	/// Publishes the given make codes, each with its code as the display name, on the region.
	/// </summary>
	/// <param name="harness">The harness whose database receives the makes.</param>
	/// <param name="codes">The make codes to publish.</param>
	/// <returns>A task that completes when the makes are published.</returns>
	public static async Task PublishAsync(SignInHarness harness, params string[] codes)
	{
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.VehicleMakes, DateTimeOffset.UtcNow, (stager, id) => stager.StageVehicleMakesAsync(id, Stream([.. codes.Select(code => new VehicleMakeEntry(code, code, []))]))).ConfigureAwait(false);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Streams the makes, as an upstream would.
	/// </summary>
	/// <param name="makes">The makes.</param>
	/// <returns>The stream.</returns>
	private static async IAsyncEnumerable<VehicleMakeEntry> Stream(IReadOnlyList<VehicleMakeEntry> makes)
	{
		foreach (var make in makes)
		{
			await Task.Yield();
			yield return make;
		}
	}
	#endregion
}
