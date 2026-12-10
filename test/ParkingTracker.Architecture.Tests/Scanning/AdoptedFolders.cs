namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The folders whose user texts already live in resources, and which the scanner therefore holds to the rule. The API host and the server application are in it since step 3 of ADR-0044, and the Domain since step 5; each text pull request adds its folders, and the last one replaces the list with <c>src</c> (ADR-0044, delivery steps 6 to 8).
/// </summary>
public static class AdoptedFolders
{
	#region Static Instances
	/// <summary>
	/// The folders to scan, relative to the repository root, with forward slashes.
	/// </summary>
	public static readonly IReadOnlyList<string> Paths =
	[
		"src/Containers/API",
		"src/Core/ParkingTracker.Domain",
		"src/Core/ParkingTracker.Backend.Application",
		"src/Containers/UI/Hosting/ParkingTracker.App/Features/ParkingDetection",
		"src/Containers/UI/Hosting/ParkingTracker.App/Features/Localization",
	];
	#endregion
}
