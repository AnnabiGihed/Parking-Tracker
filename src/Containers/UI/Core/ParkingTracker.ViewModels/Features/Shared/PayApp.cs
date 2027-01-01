namespace ParkingTracker.ViewModels.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : A parking payment application the user can open from a paid spot. Payment happens in the operator's own app.
/// </summary>
/// <param name="Name">The name on the button.</param>
/// <param name="PackageName">The Android package name, which opens the application when it is installed.</param>
/// <param name="Website">The website of the operator, for a phone that has neither the application nor a store.</param>
public sealed record PayApp(string Name, string PackageName, Uri Website)
{
	#region Properties
	/// <summary>
	/// Gets the page of the application in the store of the phone, where the user can install it.
	/// </summary>
	public Uri StorePage => new($"market://details?id={PackageName}");
	#endregion
}
