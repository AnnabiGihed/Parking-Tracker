namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rule of the memory copies of the account resources that does not depend on the kind of resource (ADR-0043 section 4).
/// </summary>
internal static class ResourceMemory
{
	#region Static Instances
	/// <summary>
	/// How long a copy that the server confirmed is served without a new request.
	/// </summary>
	public static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(30);
	#endregion
}
