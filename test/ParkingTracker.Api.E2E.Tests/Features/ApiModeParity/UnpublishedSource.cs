namespace ParkingTracker.Api.E2E.Tests.Features.ApiModeParity;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A source of a recorded scenario that is not published for the API-mode run, because upstream failed when it was
///              recorded. It keeps the failure message of the upstream run and the one the API adapter gives for data that is not
///              published, so that the two can be told apart as the only text difference the suite accepts (architecture 6.7).
/// </summary>
/// <param name="Source">The name of the source, for example <c>Zones</c>.</param>
/// <param name="UpstreamMessage">The failure message of the upstream run, for example <c>parking.brussels HTTP 500</c>.</param>
/// <param name="ApiMessage">The failure message of the adapter for the same data, for example <c>parking.brussels out of date</c>.</param>
internal sealed record UnpublishedSource(string Source, string UpstreamMessage, string ApiMessage);
