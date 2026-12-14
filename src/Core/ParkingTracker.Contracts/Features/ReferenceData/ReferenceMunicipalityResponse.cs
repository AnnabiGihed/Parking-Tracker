namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One municipality of the region and how its residents' card works.
/// </summary>
/// <param name="Id">The stable identifier, for example <c>saint-gilles</c>.</param>
/// <param name="Name">The French display name.</param>
/// <param name="NameNl">The Dutch display name.</param>
/// <param name="Mu">The municipality name exactly as parking.brussels writes it.</param>
/// <param name="Kind">How the residents' card works: Streets, Mailles, Whole, Wsl or Unknown.</param>
/// <param name="Prefixes">The zone-code prefixes of the mailles; empty unless the kind is Mailles.</param>
/// <param name="Lims">The codes of the tolerance agreements with neighbouring municipalities; empty when none.</param>
/// <param name="NoteKey">The key of the explanation shown when the card cannot be checked automatically, or <see langword="null"/>; the phone writes the text.</param>
public sealed record ReferenceMunicipalityResponse(
	string Id,
	string Name,
	string NameNl,
	string Mu,
	string Kind,
	IReadOnlyList<string> Prefixes,
	IReadOnlyList<string> Lims,
	string? NoteKey);
