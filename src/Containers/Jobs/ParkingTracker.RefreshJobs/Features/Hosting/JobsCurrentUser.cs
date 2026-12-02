using Pivot.Framework.Application.Abstractions;

namespace ParkingTracker.RefreshJobs.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Names the actor of the audit stamps the jobs host writes: nobody signs in to the host, so every change it saves is
///              stamped with the constant <see cref="Actor"/>.
/// </summary>
public sealed class JobsCurrentUser : ICurrentUserProvider
{
	#region Constants
	/// <summary>
	/// The actor that the audit stamps of the jobs host carry.
	/// </summary>
	public const string Actor = "RefreshJobs";
	#endregion

	#region ICurrentUserProvider Implementation
	/// <inheritdoc />
	public string GetCurrentUser()
	{
		return Actor;
	}
	#endregion
}
