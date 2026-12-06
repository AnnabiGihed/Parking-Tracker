using System.Text.Json;
using System.Text.Json.Serialization;
using ParkingTracker.Contracts.Features.ClientConfig;

namespace ParkingTracker.Infrastructure.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The generated JSON metadata of the answer of <c>GET client-config</c>, which the phone also keeps as its cached copy, so that
///              reading and writing it needs no reflection and survives trimming. Names are camel case, as the API writes them.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ClientConfigResponse))]
internal sealed partial class ClientConfigJsonContext : JsonSerializerContext
{
}
