using System.Text.Json;
using System.Text.Json.Serialization;
using ParkingTracker.Contracts.Features.ParkingData.AddressPoints;
using ParkingTracker.Contracts.Features.ParkingData.CarParks;
using ParkingTracker.Contracts.Features.ParkingData.ChargingPoints;
using ParkingTracker.Contracts.Features.ParkingData.Mailles;
using ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;
using ParkingTracker.Contracts.Features.ParkingData.ParkingRules;
using ParkingTracker.Contracts.Features.ParkingData.ReservedSpaces;
using ParkingTracker.Contracts.Features.ParkingData.Works;
using ParkingTracker.Contracts.Features.ParkingData.Zones;

namespace ParkingTracker.Infrastructure.Features.ParkingDataApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Source-generated JSON metadata for the answers of the parking data endpoints, so that the phone's adapter reads them
///              without reflection. The API writes camelCase, which is the web default.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ZonesResponse))]
[JsonSerializable(typeof(ReservedSpacesResponse))]
[JsonSerializable(typeof(MaillesResponse))]
[JsonSerializable(typeof(MailleOptionsResponse))]
[JsonSerializable(typeof(AddressPointsResponse))]
[JsonSerializable(typeof(ParkingRulesResponse))]
[JsonSerializable(typeof(WorksResponse))]
[JsonSerializable(typeof(CarParksResponse))]
[JsonSerializable(typeof(ChargingPointsResponse))]
[JsonSerializable(typeof(OfficialListsStatusResponse))]
internal sealed partial class ParkingDataApiJsonContext : JsonSerializerContext
{
}
