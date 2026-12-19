namespace ParkingTracker.Backend.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The switches of spot availability the use cases read (ADR-0045 section 6): the kill switch and the oldest app version
///              whose events count. The host binds them from its configuration, so the use cases hold no configuration type.
/// </summary>
public interface IAvailabilitySettings
{
	#region Properties
	/// <summary>
	/// Gets a value indicating whether the server receives and publishes spot availability; <see langword="false"/> until the owner switches it on.
	/// </summary>
	bool Enabled { get; }

	/// <summary>
	/// Gets the oldest app version whose events count, as <c>major.minor.build</c>. An event that names an older version, or none, is answered but not counted.
	/// </summary>
	Version MinimumAppVersion { get; }
	#endregion
}
