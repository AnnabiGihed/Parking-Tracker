using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Domain.Features.Cars.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Where and when the user parked the car, with what the app said at that moment, so that the user can walk back to
///              it. It is saved as the <c>pt.car</c> value of the first version of the app.
/// </summary>
/// <param name="Point">Where the car is.</param>
/// <param name="Time">When the position was saved.</param>
/// <param name="Status">The headline the app showed, for example <c>Paid parking</c>; empty when unknown.</param>
/// <param name="Where">Where the car is, in words; empty when unknown.</param>
/// <param name="AccuracyMetres">
/// The accuracy of the fix the car was saved at, in metres, or <see langword="null"/> when it was saved at a pin or at an old fix, or when the
/// device gave none.
/// </param>
/// <param name="SpaceConfirmed">Whether the driver confirmed that <paramref name="Point"/> is the marked space the car stands in; <see langword="false"/> for a position from the phone's location alone. Only a confirmed space can be shown to others (ADR-0054).</param>
/// <param name="PlaceKind">Whether the car stands on the street or in a car park (ADR-0055).</param>
public sealed record ParkedCar(GeoPoint Point, DateTimeOffset Time, string Status, string Where, double? AccuracyMetres = null, bool SpaceConfirmed = false, ParkingPlaceKind PlaceKind = ParkingPlaceKind.Street)
{
	#region Static Instances
	/// <summary>
	/// How far apart two readings of one parking's time may be: the server and the alarms of the phone keep it less exactly than the phone's clock.
	/// </summary>
	private static readonly TimeSpan SameParkingTolerance = TimeSpan.FromSeconds(1);
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the car stands in a car park, by the guess of the app or the word of the driver. Such a car
	/// takes no space on the street, so nothing about it is shared.
	/// </summary>
	public bool IsInCarPark => PlaceKind != ParkingPlaceKind.Street;
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether this is the car of the parking that began at <paramref name="parkedAt"/>.
	/// </summary>
	/// <param name="parkedAt">When that parking began.</param>
	/// <returns><see langword="true"/> when the two times are less than a second apart.</returns>
	public bool IsParkingOf(DateTimeOffset parkedAt) => (Time - parkedAt).Duration() < SameParkingTolerance;

	/// <summary>
	/// Tells whether the car was parked after the parking that began at <paramref name="parkedAt"/>.
	/// </summary>
	/// <param name="parkedAt">When that parking began.</param>
	/// <returns><see langword="true"/> when this car is at least a second newer.</returns>
	public bool IsParkedAfter(DateTimeOffset parkedAt) => Time - parkedAt >= SameParkingTolerance;
	#endregion
}
