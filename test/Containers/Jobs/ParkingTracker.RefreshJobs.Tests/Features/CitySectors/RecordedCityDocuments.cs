using System.Security.Cryptography;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;

namespace ParkingTracker.RefreshJobs.Tests.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recorded City of Brussels sector documents of the tests (ADR-0043 step 11): the ten PDFs as the site served them on
///              2026-12-12, which are the ones the seed file of the City sectors was built from (the SHA-256 of each is the one the seed
///              holds), and the seeded sectors they must give back. A document is found by the last segment of its address.
/// </summary>
internal static class RecordedCityDocuments
{
	#region Static Instances
	/// <summary>
	/// The folder the recorded documents are copied to next to the test assembly.
	/// </summary>
	private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Fixtures", "CitySectors");
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads a recorded document.
	/// </summary>
	/// <param name="address">The address of the document, for example <c>https://www.bruxelles.be/sites/default/files/bxl/LOUISE.pdf</c>.</param>
	/// <returns>The bytes of the PDF.</returns>
	public static byte[] Read(string address)
	{
		return File.ReadAllBytes(Path.Combine(Folder, Uri.UnescapeDataString(new Uri(address).Segments[^1])));
	}

	/// <summary>
	/// Reads the SHA-256 of a recorded document.
	/// </summary>
	/// <param name="address">The address of the document.</param>
	/// <returns>The hash in lower-case hexadecimal.</returns>
	public static string Sha256Of(string address)
	{
		return Convert.ToHexStringLower(SHA256.HashData(Read(address)));
	}

	/// <summary>
	/// Reads the sectors of the seed file, which the recorded documents must give back.
	/// </summary>
	/// <returns>The seeded City sectors, in file order.</returns>
	public static IReadOnlyList<SectorDefinition> SeededSectors()
	{
		return ReferenceSeedReader.ReadCitySectors();
	}
	#endregion
}
