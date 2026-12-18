using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The reference data of a test, read from the seed files of the server (the only copy of the files, ADR-0043): the data the API
///              publishes, without a network call, so that the recorded scenarios decide against the real municipalities and sectors.
/// </summary>
public sealed class SeedReferenceData : IReferenceData
{
	#region Fields
	/// <summary>
	/// The seed data, read once.
	/// </summary>
	private static readonly ReferenceDataSet Data = new(ReferenceSeedReader.ReadMunicipalities(), ReferenceSeedReader.ReadCitySectors(), ReferenceSeedReader.ReadToleranceSectors(), ReferenceSeedReader.ReadVehicleMakes());
	#endregion

	#region IReferenceData Implementation
	/// <inheritdoc />
	public Task<Result<ReferenceDataSet>> GetReferenceDataAsync(CancellationToken cancellationToken = default) => Task.FromResult(Result.Success(Data));
	#endregion
}
