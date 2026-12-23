using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.CityDocuments.Commands.StoreCityDocument;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Stores one document the admin's phone delivered (ADR-0053). Sending the same address again replaces the document.
/// </summary>
/// <param name="Url">The address of the document on the City's website; the server never fetches it.</param>
/// <param name="Content">The bytes of the document.</param>
/// <param name="ETag">The <c>ETag</c> the City sent the phone, or <see langword="null"/>.</param>
/// <param name="LastModified">The <c>Last-Modified</c> the City sent the phone, or <see langword="null"/>.</param>
public sealed record StoreCityDocumentCommand(string Url, byte[] Content, string? ETag, string? LastModified) : ICommand;
