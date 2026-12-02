using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetOfficialDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the fingerprints of the official City documents as they were last checked (architecture 5.5); the phone
///              compares them with the ones its street lists were built from.
/// </summary>
public sealed record GetOfficialDocumentsQuery : IQuery<DataAnswer<SourceFingerprint>>;
