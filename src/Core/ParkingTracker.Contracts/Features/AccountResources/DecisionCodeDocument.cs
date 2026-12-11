namespace ParkingTracker.Contracts.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The decision the app took when the car was parked, as codes (ADR-0043, ADR-0044): the verdict and the reason key with its typed arguments, so the phone writes the sentence in the language of the account.
/// </summary>
/// <param name="Verdict">The name of the verdict, for example <c>Free</c> or <c>CantVerify</c>.</param>
/// <param name="ReasonKey">The key of the reason sentence.</param>
/// <param name="Arguments">The values the sentence needs, in the order of its placeholders, at most 8.</param>
public sealed record DecisionCodeDocument(string Verdict, string ReasonKey, IReadOnlyList<ReasonArgumentDocument> Arguments);
