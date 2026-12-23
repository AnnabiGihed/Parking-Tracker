namespace ParkingTracker.Backend.Application.Features.CityDocuments.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One document of the City of Brussels as the admin's phone delivered it (ADR-0053). It waits in the database until the
///              jobs host has used the delivery, or until it expires.
/// </summary>
/// <param name="Url">The address of the document on the City's website.</param>
/// <param name="Content">The bytes of the document.</param>
/// <param name="ETag">The <c>ETag</c> the City sent the phone, or <see langword="null"/>.</param>
/// <param name="LastModified">The <c>Last-Modified</c> the City sent the phone, or <see langword="null"/>.</param>
/// <param name="Sha256">The SHA-256 of the bytes, computed by the server.</param>
/// <param name="ReceivedAtUtc">When the server received the document, in UTC.</param>
public sealed record CityDocumentUpload(string Url, byte[] Content, string? ETag, string? LastModified, string Sha256, DateTimeOffset ReceivedAtUtc);
