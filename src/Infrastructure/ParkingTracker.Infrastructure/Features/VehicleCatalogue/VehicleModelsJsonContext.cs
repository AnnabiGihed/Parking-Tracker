using System.Text.Json;
using System.Text.Json.Serialization;
using ParkingTracker.Contracts.Features.VehicleCatalogue;

namespace ParkingTracker.Infrastructure.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Source-generated JSON metadata for the answer of <c>GET /api/v1/vehicle-catalogue/makes/{makeCode}/models</c>, so that reading it needs no reflection.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(VehicleModelsResponse))]
internal sealed partial class VehicleModelsJsonContext : JsonSerializerContext
{
}
