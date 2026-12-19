namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The addresses of the City of Brussels documents the check reads today, written out once in the tests: the ten street
///              lists of the sectors and the border agreement of the sector Louise. The production list comes from the published City
///              sectors and tolerance sectors (ADR-0043); this list is the fixed expectation of which documents the check reads, and
///              the one the recorded upstream answers.
/// </summary>
internal static class TodaysCityDocuments
{
	#region Static Instances
	/// <summary>
	/// The addresses of the street lists, one per City sector, distinct and in ordinal order.
	/// </summary>
	public static readonly IReadOnlyList<string> StreetListUrls =
	[
		"https://www.bruxelles.be/sites/default/files/bxl/BOIS%20DE%20LA%20CAMBRE.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/DE%20WAND%20NOH_0.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/HAREN.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/HEYSEL%20VERREGAT.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/LAEKEN.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/LOUISE.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/NORD_2.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/PENTAGONE.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/ROOSEVELT.pdf",
		"https://www.bruxelles.be/sites/default/files/bxl/SCHUMAN.pdf",
	];

	/// <summary>
	/// The addresses of every document the check reads, distinct and in ordinal order: the street lists, then the border agreement.
	/// </summary>
	public static readonly IReadOnlyList<string> Urls =
	[
		.. StreetListUrls,
		"https://www.bruxelles.be/sites/default/files/bxl/accord%20limitrophe%20Louise%20-%20Ixelles.pdf",
	];
	#endregion
}
