using Pivot.Framework.Application.Abstractions;

namespace ParkingTracker.ShadowCompare.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The acting user of the comparison host, for the audit stamp the database context asks for.
/// </summary>
public sealed class ShadowCurrentUser : ICurrentUserProvider
{
	#region Constants
	/// <summary>
	/// The name stamped as the actor.
	/// </summary>
	public const string Actor = "ShadowCompare";
	#endregion

	#region ICurrentUserProvider Implementation
	/// <inheritdoc />
	public string GetCurrentUser() => Actor;
	#endregion
}
