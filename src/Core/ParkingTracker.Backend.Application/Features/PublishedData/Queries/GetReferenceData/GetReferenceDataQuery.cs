using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the reference data of the phone in one answer (ADR-0043): the municipalities, the City sectors and the
///              sectors that carry tolerance agreements, as they were last published. The answer holds exactly one
///              <see cref="ReferenceDataSet"/>, and one freshness entry per source that tells when that source was published.
/// </summary>
public sealed record GetReferenceDataQuery : IQuery<DataAnswer<ReferenceDataSet>>;
