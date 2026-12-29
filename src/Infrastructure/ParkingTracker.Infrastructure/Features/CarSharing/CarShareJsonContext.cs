using System.Text.Json;
using System.Text.Json.Serialization;
using ParkingTracker.Contracts.Features.CarSharing;

namespace ParkingTracker.Infrastructure.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Source-generated JSON of the shared car, safe under trimming.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(CarAnswerResponse))]
[JsonSerializable(typeof(CarShareResponse))]
[JsonSerializable(typeof(CarShareCodeResponse))]
[JsonSerializable(typeof(JoinCarShareRequest))]
internal sealed partial class CarShareJsonContext : JsonSerializerContext
{
}
