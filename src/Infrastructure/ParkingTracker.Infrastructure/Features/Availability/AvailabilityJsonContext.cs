using System.Text.Json;
using System.Text.Json.Serialization;
using ParkingTracker.Contracts.Features.Availability;

namespace ParkingTracker.Infrastructure.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The source-generated JSON metadata of the availability contracts, so that the phone serialises without reflection.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(AvailabilityEventRequest))]
[JsonSerializable(typeof(AvailabilityResponse))]
internal sealed partial class AvailabilityJsonContext : JsonSerializerContext
{
}
