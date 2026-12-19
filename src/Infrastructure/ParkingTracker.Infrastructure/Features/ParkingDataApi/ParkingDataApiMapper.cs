using ParkingTracker.Contracts.Features.ParkingData.AddressPoints;
using ParkingTracker.Contracts.Features.ParkingData.CarParks;
using ParkingTracker.Contracts.Features.ParkingData.ChargingPoints;
using ParkingTracker.Contracts.Features.ParkingData.Mailles;
using ParkingTracker.Contracts.Features.ParkingData.ParkingRules;
using ParkingTracker.Contracts.Features.ParkingData.ReservedSpaces;
using ParkingTracker.Contracts.Features.ParkingData.Works;
using ParkingTracker.Contracts.Features.ParkingData.Zones;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.HouseNumbers;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;

namespace ParkingTracker.Infrastructure.Features.ParkingDataApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the transport records of the parking data endpoints back into the domain value objects, field by field, as
///              the inverse of the API's own mapper, so that the round trip through the server loses nothing. Geometries are the
///              EPSG:3857 pairs the server sends; an answer whose shape or enum text is not one the server writes is a
///              <see cref="FormatException"/>, which the client reports as an unreadable answer.
/// </summary>
internal static class ParkingDataApiMapper
{
	#region Public Methods
	/// <summary>
	/// Maps a street surface.
	/// </summary>
	/// <param name="zone">The transport record.</param>
	/// <returns>The street surface.</returns>
	public static ZoneSurface ToDomain(ZoneSurfaceResponse zone)
	{
		return new ZoneSurface(zone.Id, zone.FrenchName, zone.DutchName, zone.Municipality, zone.ColourCode, zone.ZoneCode, ToShape(zone.Polygons), zone.Segment);
	}

	/// <summary>
	/// Maps a reserved space.
	/// </summary>
	/// <param name="space">The transport record.</param>
	/// <returns>The reserved space.</returns>
	public static ReservedSpace ToDomain(ReservedSpaceResponse space) => new(new GeoPoint(space.Latitude, space.Longitude), space.ReservationType);

	/// <summary>
	/// Maps a sector maille.
	/// </summary>
	/// <param name="maille">The transport record.</param>
	/// <returns>The maille.</returns>
	public static SectorMaille ToDomain(MailleResponse maille) => new(maille.ZoneCode, maille.NameFrench, ToShape(maille.Polygons));

	/// <summary>
	/// Maps a maille option.
	/// </summary>
	/// <param name="option">The transport record.</param>
	/// <returns>The option.</returns>
	public static MailleOption ToDomain(MailleOptionResponse option) => new(option.ZoneCode, option.NameFrench);

	/// <summary>
	/// Maps an address point.
	/// </summary>
	/// <param name="point">The transport record.</param>
	/// <returns>The address point.</returns>
	public static AddressPoint ToDomain(AddressPointResponse point) => new(point.Text, new HouseNumber(point.HouseNumber, point.HouseLetter), new MercatorPoint(point.X, point.Y));

	/// <summary>
	/// Maps a parking rule.
	/// </summary>
	/// <param name="rule">The transport record.</param>
	/// <returns>The rule.</returns>
	/// <exception cref="FormatException">The zone type or a day is not a name the server writes.</exception>
	public static ParkingRule ToDomain(ParkingRuleResponse rule)
	{
		ZoneType? type = rule.ZoneType is null ? null : ParseEnum<ZoneType>(rule.ZoneType);
		var days = rule.PaidDays.Select(ParseEnum<DayOfWeek>).ToHashSet();
		return new ParkingRule(type, rule.Name, days, rule.StartHour, rule.EndHour, rule.PaidOnHolidays, rule.Charge60, rule.FreeTime, rule.MaxTime, rule.Fee);
	}

	/// <summary>
	/// Maps a roadwork or event.
	/// </summary>
	/// <param name="item">The transport record.</param>
	/// <returns>The work item.</returns>
	/// <exception cref="FormatException">The kind is not a name the server writes, or a coordinate is not a pair.</exception>
	public static WorkItem ToDomain(WorkItemResponse item)
	{
		return new WorkItem(
			ParseEnum<WorkKind>(item.Kind),
			item.Points?.Select(point => new GeoPoint(point.Latitude, point.Longitude)).ToList(),
			item.Polygons is null ? null : ToShape(item.Polygons),
			item.Title,
			item.Where,
			item.To,
			item.From,
			item.By,
			item.Link);
	}

	/// <summary>
	/// Maps a car park.
	/// </summary>
	/// <param name="carPark">The transport record.</param>
	/// <returns>The car park.</returns>
	public static CarPark ToDomain(CarParkResponse carPark)
	{
		return new CarPark(new GeoPoint(carPark.Latitude, carPark.Longitude), carPark.Name, carPark.Address, carPark.Capacity, carPark.DisabledCapacity, carPark.Operator, carPark.Phone, carPark.MaxHeight);
	}

	/// <summary>
	/// Maps a charging point.
	/// </summary>
	/// <param name="point">The transport record.</param>
	/// <returns>The charging point.</returns>
	public static ChargingPoint ToDomain(ChargingPointResponse point)
	{
		return new ChargingPoint(new GeoPoint(point.Latitude, point.Longitude), point.Operator, point.Points, point.Power, point.Standard, point.Type);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Rebuilds a surface shape from polygons of rings of coordinate pairs.
	/// </summary>
	/// <param name="polygons">The polygons as the server writes them.</param>
	/// <returns>The shape.</returns>
	/// <exception cref="FormatException">A coordinate is not a pair.</exception>
	private static SurfaceShape ToShape(IReadOnlyList<IReadOnlyList<IReadOnlyList<double[]>>> polygons)
	{
		return new SurfaceShape(polygons
			.Select(polygon => (IReadOnlyList<IReadOnlyList<MercatorPoint>>)polygon
				.Select(ring => (IReadOnlyList<MercatorPoint>)ring.Select(ToPoint).ToList())
				.ToList())
			.ToList());
	}

	/// <summary>
	/// Reads one coordinate pair.
	/// </summary>
	/// <param name="pair">The X and Y values.</param>
	/// <returns>The point.</returns>
	/// <exception cref="FormatException">The array does not hold exactly two values.</exception>
	private static MercatorPoint ToPoint(double[] pair)
	{
		return pair is { Length: 2 } ? new MercatorPoint(pair[0], pair[1]) : throw new FormatException("A coordinate must be a pair of numbers.");
	}

	/// <summary>
	/// Reads the text of an enumeration the server writes with <c>ToString</c>.
	/// </summary>
	/// <typeparam name="TEnum">The enumeration.</typeparam>
	/// <param name="text">The text.</param>
	/// <returns>The value.</returns>
	/// <exception cref="FormatException">The text is not a member name.</exception>
	private static TEnum ParseEnum<TEnum>(string text)
		where TEnum : struct, Enum
	{
		return Enum.TryParse<TEnum>(text, false, out var value) && Enum.IsDefined(value) ? value : throw new FormatException($"'{text}' is not a {typeof(TEnum).Name}.");
	}
	#endregion
}
