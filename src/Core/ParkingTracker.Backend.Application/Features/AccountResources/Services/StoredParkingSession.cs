using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The plain document that is encrypted into <c>account_parking_sessions</c>: the fields of <see cref="ParkingSessionDocument"/>, in
///              the same shape as the rows written before it, and the claim on the occupied space (ADR-0054). It is a type of its own so that
///              the identifier of the claim never leaves the server and can never be sent by a phone.
/// </summary>
/// <param name="ParkedAt">When the position was saved.</param>
/// <param name="Latitude">The latitude in degrees.</param>
/// <param name="Longitude">The longitude in degrees.</param>
/// <param name="AccuracyMeters">The accuracy of the fix in metres, or <see langword="null"/> when unknown.</param>
/// <param name="PlaceLabel">Where the car is in words, or <see langword="null"/>.</param>
/// <param name="Decision">What the app said then, as codes, or <see langword="null"/> when no decision was taken.</param>
/// <param name="Timer">The running timer, or <see langword="null"/> when there is none.</param>
/// <param name="SpaceConfirmed">Whether the driver confirmed that the position is the marked space of the car.</param>
/// <param name="ClaimId">The claim on the occupied space, or <see langword="null"/> when the space is not shown.</param>
/// <param name="PlaceKind">The car park code (ADR-0055), or <see langword="null"/> on the street.</param>
public sealed record StoredParkingSession(DateTimeOffset ParkedAt, double Latitude, double Longitude, double? AccuracyMeters, string? PlaceLabel, DecisionCodeDocument? Decision, TimerDocument? Timer, bool SpaceConfirmed = false, Guid? ClaimId = null, string? PlaceKind = null)
{
	#region Factory Methods
	/// <summary>
	/// Creates the stored form of a session.
	/// </summary>
	/// <param name="session">The session the phone sent.</param>
	/// <param name="claimId">The claim on its space, or <see langword="null"/> when the space is not shown.</param>
	/// <returns>The document to encrypt.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> is <see langword="null"/>.</exception>
	public static StoredParkingSession Create(ParkingSessionDocument session, Guid? claimId)
	{
		ArgumentNullException.ThrowIfNull(session);
		return new StoredParkingSession(session.ParkedAt, session.Latitude, session.Longitude, session.AccuracyMeters, session.PlaceLabel, session.Decision, session.Timer, session.SpaceConfirmed, claimId, session.PlaceKind);
	}
	#endregion
}
