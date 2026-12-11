namespace ParkingTracker.Contracts.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One typed value of the reason of a stored decision (ADR-0044), kept as a code and never as a sentence.
/// </summary>
/// <param name="Kind">The type of the value, for example <c>Name</c>, <c>Date</c> or <c>Metres</c>.</param>
/// <param name="Value">The value as text.</param>
public sealed record ReasonArgumentDocument(string Kind, string Value);
