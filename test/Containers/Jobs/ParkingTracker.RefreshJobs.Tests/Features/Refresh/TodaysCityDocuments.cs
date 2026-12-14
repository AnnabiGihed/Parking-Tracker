namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The addresses of the ten City of Brussels documents the check reads today, written out once in the tests. The
///              production list now comes from the published City sectors (ADR-0043); this list is the fixed expectation that proves
///              the move to the database did not change which documents the check reads, and the one the recorded upstream answers.
/// </summary>
internal static class TodaysCityDocuments
{
	#region Static Instances
	/// <summary>
	/// Gets the addresses of the documents, distinct and in ordinal order.
	/// </summary>
	public static readonly IReadOnlyList<string> Urls =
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
	#endregion
}
