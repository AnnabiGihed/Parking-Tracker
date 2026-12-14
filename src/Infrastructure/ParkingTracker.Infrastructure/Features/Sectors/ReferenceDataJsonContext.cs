using System.Text.Json;
using System.Text.Json.Serialization;
using ParkingTracker.Contracts.Features.ReferenceData;

namespace ParkingTracker.Infrastructure.Features.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Source-generated JSON metadata for the answer of <c>GET /api/v1/reference-data</c>, so that reading it needs no reflection.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ReferenceDataResponse))]
internal sealed partial class ReferenceDataJsonContext : JsonSerializerContext
{
}
