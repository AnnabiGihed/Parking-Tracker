using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;

namespace ParkingTracker.Backend.Application.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The in-memory holder of the published state (ADR-0045 section 3). The state is replaced as a whole, so a reader sees one
///              consistent value, and it is served only until its boundary: a computation that fails leaves a state that stops being served
///              at the next boundary, so nothing older than its time is ever published.
/// </summary>
public sealed class PublishedAvailabilityState : IPublishedAvailability
{
	#region Fields
	/// <summary>
	/// The state in force, replaced as a whole.
	/// </summary>
	private volatile PublishedAvailability? current;
	#endregion

	#region IPublishedAvailability Implementation
	/// <inheritdoc />
	public void Publish(PublishedAvailability state)
	{
		ArgumentNullException.ThrowIfNull(state);
		current = state;
	}

	/// <inheritdoc />
	public void Clear()
	{
		current = null;
	}

	/// <inheritdoc />
	public PublishedAvailability? Read(DateTimeOffset now)
	{
		var state = current;
		return state is not null && now >= state.AsOf && now < state.ValidUntil ? state : null;
	}
	#endregion
}
