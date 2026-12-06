namespace ParkingTracker.AdminWeb.Tests.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the API saw of one request in a test.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Uri">The address as the client built it.</param>
/// <param name="Headers">The request headers, by name without case.</param>
/// <param name="Body">The body text, or <see langword="null"/> without a body.</param>
public sealed record ReceivedRequest(HttpMethod Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string? Body);
