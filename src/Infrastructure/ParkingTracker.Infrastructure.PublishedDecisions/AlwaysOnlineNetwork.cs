using ParkingTracker.Application.Features.SpotDecisions.Abstractions;

namespace ParkingTracker.Infrastructure.PublishedDecisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The network status of the engine on the server, in the API and in the shadow comparison: always online, because the
///              host reads the data itself; a source it cannot read shows as that source's failure, not as an offline phone.
/// </summary>
public sealed class AlwaysOnlineNetwork : INetworkStatus
{
	#region INetworkStatus Implementation
	/// <inheritdoc />
	public bool IsOnline => true;
	#endregion
}
