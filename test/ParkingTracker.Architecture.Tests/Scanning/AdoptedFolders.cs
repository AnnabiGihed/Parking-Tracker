namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The folders whose user texts already live in resources, and which the scanner therefore holds to the rule. The API host and the server application are in it since step 3 of ADR-0044, the Domain since step 5, and the whole phone (the Application layer, the contracts, the view models, the shared components and the app host) since step 6; the admin web joins in step 7 (ADR-0044, delivery steps 6 to 8).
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
		"src/Core/ParkingTracker.Application",
		"src/Core/ParkingTracker.Contracts",
		"src/Containers/UI/Core/ParkingTracker.ViewModels",
		"src/Containers/UI/Core/ParkingTracker.Shared",
		"src/Containers/UI/Hosting/ParkingTracker.App",
	];
	#endregion
}
