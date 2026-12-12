using System.Text.Json;
using System.Text.Json.Serialization;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Profiles;

namespace ParkingTracker.Infrastructure.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Source-generated JSON metadata for the documents of the account resources (ADR-0043), so that sending and reading them needs no reflection.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(CardDocument))]
[JsonSerializable(typeof(ProfileVehicleSection))]
[JsonSerializable(typeof(ParkingSessionDocument))]
[JsonSerializable(typeof(TimerDocument))]
[JsonSerializable(typeof(PlacesDocument))]
[JsonSerializable(typeof(PlaceDocument))]
[JsonSerializable(typeof(ResourceRevisionResponse))]
[JsonSerializable(typeof(FavouriteCreatedResponse))]
internal sealed partial class AccountResourceJsonContext : JsonSerializerContext
{
}
