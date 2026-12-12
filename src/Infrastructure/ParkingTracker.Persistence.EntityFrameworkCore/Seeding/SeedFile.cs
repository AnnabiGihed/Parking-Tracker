using System.Reflection;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Seeding;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Opens a seed file embedded in this assembly (ADR-0043, the one place R13 allows data files: seeding). Every seed, whether it
///              feeds the reference data, the shadow comparison or any later seed, is read through this one door, so a file is found by
///              its name alone and a missing file is a defect of the build that fails the same way everywhere.
/// </summary>
public static class SeedFile
{
	#region Constants
	/// <summary>
	/// The file name of the points of the shadow comparison.
	/// </summary>
	public const string ShadowPoints = "shadow-points.json";

	/// <summary>
	/// The prefix of the embedded resource names; it must match the <c>LogicalName</c> of the seed files in the project file.
	/// </summary>
	private const string ResourcePrefix = "ParkingTracker.Persistence.Seeding.";
	#endregion

	#region Public Methods
	/// <summary>
	/// Opens a seed file for reading.
	/// </summary>
	/// <param name="fileName">The file name, for example <c>shadow-points.json</c>.</param>
	/// <returns>The stream of the file; the caller disposes it.</returns>
	/// <exception cref="ArgumentException"><paramref name="fileName"/> is <see langword="null"/> or empty.</exception>
	/// <exception cref="InvalidDataException">The file is not embedded in this assembly.</exception>
	public static Stream OpenRead(string fileName)
	{
		ArgumentException.ThrowIfNullOrEmpty(fileName);
		return Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + fileName)
			?? throw new InvalidDataException($"The seed file '{fileName}' is not embedded in the persistence assembly.");
	}
	#endregion
}
