using ParkingTracker.Backend.Application.Features.Availability.Models;

namespace ParkingTracker.Backend.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Holds the state that is published until the next bucket boundary (ADR-0045 section 3), in memory. A reader gets the state only
///              while it is current: once its boundary has passed without a newer one, it gives nothing, so a failed computation never
///              leaves a state older than its time.
/// </summary>
public interface IPublishedAvailability
{
	#region Methods
	/// <summary>
	/// Replaces the published state.
	/// </summary>
	/// <param name="state">The state computed at a boundary.</param>
	void Publish(PublishedAvailability state);

	/// <summary>
	/// Removes the published state, as when the feature is switched off.
	/// </summary>
	void Clear();

	/// <summary>
	/// Reads the published state when it is still current.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns>The state, or <see langword="null"/> when none was published or its boundary has passed.</returns>
	PublishedAvailability? Read(DateTimeOffset now);
	#endregion
}
