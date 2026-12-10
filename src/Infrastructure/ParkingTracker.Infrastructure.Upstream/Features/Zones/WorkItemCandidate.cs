using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;

namespace ParkingTracker.Infrastructure.Upstream.Features.Zones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A roadworks site or traffic event that is not switched off, read without looking at the clock. The start and end
///              stay as the text the comparison needs (an ISO day for a site, an ISO instant for an event) so that
///              <see cref="WorkItemParser.RoadworksInForce"/> and <see cref="WorkItemParser.EventsInForce"/> can compare them
///              with any moment.
/// </summary>
/// <param name="Item">The work item.</param>
/// <param name="StartsAt">ISO text of the start (day for a site, instant for an event), or <see langword="null"/>.</param>
/// <param name="EndsAt">ISO text of the end (day for a site, instant for an event), or <see langword="null"/>.</param>
public sealed record WorkItemCandidate(WorkItem Item, string? StartsAt, string? EndsAt);
