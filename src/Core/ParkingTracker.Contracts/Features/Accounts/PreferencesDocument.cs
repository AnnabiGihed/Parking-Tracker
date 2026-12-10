namespace ParkingTracker.Contracts.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of the signed-in account as the API reads and writes them (ADR-0044): the language the app and the
///              API answers use. On a read, <see langword="null"/> means that nothing is stored yet; on a write the value must be one
///              of the offered languages.
/// </summary>
/// <param name="Language">The two-letter language code: <c>en</c>, <c>fr</c> or <c>nl</c>.</param>
public sealed record PreferencesDocument(string? Language);
