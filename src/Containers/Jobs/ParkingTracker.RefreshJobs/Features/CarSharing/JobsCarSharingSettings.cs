using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;

namespace ParkingTracker.RefreshJobs.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The setting of the shared car in the refresh jobs, which serve no account: off. The application handlers are
///              registered as one set, so the port needs an implementation here too.
/// </summary>
public sealed class JobsCarSharingSettings : ICarSharingSettings
{
	#region ICarSharingSettings Implementation
	/// <inheritdoc />
	public bool Enabled => false;
	#endregion
}
