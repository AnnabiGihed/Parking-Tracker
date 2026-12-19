using ParkingTracker.ApiService.Resources;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Contracts.Features.ParkingData;
using ParkingTracker.Contracts.Features.ParkingData.AddressPoints;
using ParkingTracker.Contracts.Features.ParkingData.CarParks;
using ParkingTracker.Contracts.Features.ParkingData.ChargingPoints;
using ParkingTracker.Contracts.Features.ParkingData.Freshness;
using ParkingTracker.Contracts.Features.ParkingData.Mailles;
using ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;
using ParkingTracker.Contracts.Features.ParkingData.ParkingRules;
using ParkingTracker.Contracts.Features.ParkingData.ReservedSpaces;
using ParkingTracker.Contracts.Features.ParkingData.Works;
using ParkingTracker.Contracts.Features.ParkingData.Zones;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;

namespace ParkingTracker.ApiService.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the domain rows and freshness entries of a data answer into the transport records of the v1 contract. Geometries
///              keep the EPSG:3857 coordinates upstream sent, as <c>[x, y]</c> pairs; positions of markers are EPSG:4326.
/// </summary>
internal static class ParkingDataMapper
{
	#region Public Methods
	/// <summary>
	/// Maps the freshness entries of an answer.
	/// </summary>
	/// <param name="entries">The entries.</param>
	/// <returns>The transport records.</returns>
	public static IReadOnlyList<FreshnessEntryResponse> ToResponse(IReadOnlyList<FreshnessEntry> entries)
	{
		return entries.Select(entry => new FreshnessEntryResponse(
			entry.Area.Value,
			entry.Source.ToString(),
			entry.VerifiedAtUtc is { } verified ? new DateTimeOffset(DateTime.SpecifyKind(verified, DateTimeKind.Utc)) : null,
			entry.Status.ToString())).ToList();
	}

	/// <summary>
	/// Maps a street surface.
	/// </summary>
	/// <param name="zone">The surface.</param>
	/// <returns>The transport record.</returns>
	public static ZoneSurfaceResponse ToResponse(ZoneSurface zone)
	{
		return new ZoneSurfaceResponse(zone.Id, zone.FrenchName, zone.DutchName, zone.Municipality, zone.ColourCode, zone.ZoneCode, ToPolygons(zone.Shape), zone.Segment);
	}

	/// <summary>
	/// Maps an on-street space.
	/// </summary>
	/// <param name="space">The space.</param>
	/// <returns>The transport record.</returns>
	public static ReservedSpaceResponse ToResponse(ReservedSpace space)
	{
		return new ReservedSpaceResponse(space.Point.Latitude, space.Point.Longitude, space.ReservationType);
	}

	/// <summary>
	/// Maps a maille.
	/// </summary>
	/// <param name="maille">The maille.</param>
	/// <returns>The transport record.</returns>
	public static MailleResponse ToResponse(SectorMaille maille)
	{
		return new MailleResponse(maille.ZoneCode, maille.NameFrench, ToPolygons(maille.Shape));
	}

	/// <summary>
	/// Maps a maille option.
	/// </summary>
	/// <param name="option">The option.</param>
	/// <returns>The transport record.</returns>
	public static MailleOptionResponse ToResponse(MailleOption option)
	{
		return new MailleOptionResponse(option.ZoneCode, option.NameFrench);
	}

	/// <summary>
	/// Maps an address point.
	/// </summary>
	/// <param name="point">The address point.</param>
	/// <returns>The transport record.</returns>
	public static AddressPointResponse ToResponse(AddressPoint point)
	{
		return new AddressPointResponse(point.Text, point.House.Number, point.House.Letter, point.Position.X, point.Position.Y);
	}

	/// <summary>
	/// Maps a parking rule in force.
	/// </summary>
	/// <param name="entry">The rule with its zone code.</param>
	/// <returns>The transport record.</returns>
	public static ParkingRuleResponse ToResponse(ParkingRuleInForce entry)
	{
		var rule = entry.Rule;
		return new ParkingRuleResponse(
			entry.Code,
			rule.Type?.ToString(),
			rule.Name,
			rule.PaidDays.OrderBy(day => ((int)day + 6) % 7).Select(day => day.ToString()).ToList(),
			rule.StartHour,
			rule.EndHour,
			rule.PaidOnHolidays,
			rule.Charge60,
			rule.FreeTime,
			rule.MaxTime,
			rule.Fee);
	}

	/// <summary>
	/// Maps a roadwork or event.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns>The transport record.</returns>
	public static WorkItemResponse ToResponse(WorkItem item)
	{
		return new WorkItemResponse(
			item.Kind.ToString(),
			item.Points?.Select(point => new PointResponse(point.Latitude, point.Longitude)).ToList(),
			item.Surface is null ? null : ToPolygons(item.Surface),
			TitleOf(item),
			item.Where,
			item.To,
			item.From,
			item.By,
			item.Link);
	}

	/// <summary>
	/// Maps a car park.
	/// </summary>
	/// <param name="carPark">The car park.</param>
	/// <returns>The transport record.</returns>
	public static CarParkResponse ToResponse(CarPark carPark)
	{
		return new CarParkResponse(carPark.Point.Latitude, carPark.Point.Longitude, carPark.Name, carPark.Address, carPark.Capacity, carPark.DisabledCapacity, carPark.Operator, carPark.Phone, carPark.MaxHeight);
	}

	/// <summary>
	/// Maps a charging point.
	/// </summary>
	/// <param name="point">The charging point.</param>
	/// <returns>The transport record.</returns>
	public static ChargingPointResponse ToResponse(ChargingPoint point)
	{
		return new ChargingPointResponse(point.Point.Latitude, point.Point.Longitude, point.Operator, point.Points, point.Power, point.Standard, point.Type);
	}

	/// <summary>
	/// Maps the fingerprint of an official document.
	/// </summary>
	/// <param name="document">The fingerprint.</param>
	/// <returns>The transport record.</returns>
	public static OfficialDocumentResponse ToResponse(SourceFingerprint document)
	{
		return new OfficialDocumentResponse(document.Url, document.ETag, document.Length, document.LastModified, document.Sha256);
	}

	/// <summary>
	/// Finds when the oldest dataset of an answer was verified, the date a map layer shows as its age.
	/// </summary>
	/// <param name="entries">The freshness entries of the answer, which are never empty.</param>
	/// <returns>The oldest verification moment.</returns>
	public static DateTimeOffset OldestVerification(IReadOnlyList<FreshnessEntry> entries)
	{
		var oldest = entries.Min(entry => entry.VerifiedAtUtc) ?? DateTime.UnixEpoch;
		return new DateTimeOffset(DateTime.SpecifyKind(oldest, DateTimeKind.Utc));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Turns a shape into polygons of rings of <c>[x, y]</c> pairs.
	/// </summary>
	/// <param name="shape">The shape.</param>
	/// <returns>The nested lists.</returns>
	private static List<IReadOnlyList<IReadOnlyList<double[]>>> ToPolygons(SurfaceShape shape)
	{
		return shape.Polygons
			.Select(polygon => (IReadOnlyList<IReadOnlyList<double[]>>)polygon
				.Select(ring => (IReadOnlyList<double[]>)ring.Select(point => new[] { point.X, point.Y }).ToList())
				.ToList())
			.ToList();
	}

	/// <summary>
	/// Gets the title of a roadworks site or event: the stored one, or a title by kind in the language of the request when the source gave none, so that a phone without a fallback of its own never shows an empty title.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <returns>The title.</returns>
	private static string TitleOf(WorkItem item)
	{
		if (!string.IsNullOrWhiteSpace(item.Title))
		{
			return item.Title;
		}

		return item.Kind == WorkKind.Event ? ProblemTexts.WorkTitleEvent : ProblemTexts.WorkTitleRoadworks;
	}
	#endregion
}
