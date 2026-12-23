using System.Text.Json;
using System.Text.Json.Serialization;
using ParkingTracker.Contracts.Features.OccupiedSpaces;

namespace ParkingTracker.Infrastructure.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The JSON source generation for the answer of <c>GET /api/v1/occupied-spaces</c>, because the trimmed app has no reflection.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(OccupiedSpacesResponse))]
internal sealed partial class OccupiedSpacesJsonContext : JsonSerializerContext
{
}
