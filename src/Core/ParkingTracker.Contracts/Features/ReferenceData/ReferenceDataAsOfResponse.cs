namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : When each source of the reference data was last published. The reference data never goes stale, so the answer says
///              how old it is and leaves it to the reader to show that.
/// </summary>
/// <param name="Municipalities">When the municipalities were last published, in UTC.</param>
/// <param name="CitySectors">When the City sectors were last published, in UTC.</param>
/// <param name="ToleranceSectors">When the tolerance sectors were last published, in UTC.</param>
/// <param name="VehicleMakes">When the vehicle makes were last published, in UTC; <see langword="null"/> while they were never published (the list is then empty).</param>
/// <param name="LowEmissionZone">When the low-emission zone rules were last published, in UTC; <see langword="null"/> while they were never published.</param>
public sealed record ReferenceDataAsOfResponse(DateTimeOffset Municipalities, DateTimeOffset CitySectors, DateTimeOffset ToleranceSectors, DateTimeOffset? VehicleMakes, DateTimeOffset? LowEmissionZone = null);
