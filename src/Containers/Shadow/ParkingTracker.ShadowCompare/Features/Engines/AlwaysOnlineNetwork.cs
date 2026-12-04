using ParkingTracker.Application.Features.SpotDecisions.Abstractions;

namespace ParkingTracker.ShadowCompare.Features.Engines;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The network status of the comparison: always online, because the host reaches the upstream sources and the database itself;
///              an unreachable one shows as that source's failure, not as an offline phone.
/// </summary>
public sealed class AlwaysOnlineNetwork : INetworkStatus
{
	#region INetworkStatus Implementation
	/// <inheritdoc />
	public bool IsOnline => true;
	#endregion
}
