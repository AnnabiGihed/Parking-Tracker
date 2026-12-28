namespace ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Names every sentence the decision can give the user (ADR-0044): the Domain says which sentence applies and with
///              which arguments, and the Application layer writes it in the language of the user. A code is never renamed once
///              released, because the text files are keyed by it.
/// </summary>
public enum ReasonCode
{
	#region Preconditions
	/// <summary>
	/// No parking card is set up: add one first.
	/// </summary>
	NoCard,

	/// <summary>
	/// The device is offline and the app only answers with live data.
	/// </summary>
	Offline,

	/// <summary>
	/// The connection was lost while the app was open.
	/// </summary>
	ConnectionLost,

	/// <summary>
	/// The point is not on a street with parking rules. No argument.
	/// </summary>
	OffStreet,

	/// <summary>
	/// The GPS is not precise enough yet. Arguments: the accuracy and the accuracy needed, in metres.
	/// </summary>
	GpsNotPrecise,
	#endregion

	#region Sources
	/// <summary>
	/// The street surfaces of parking.brussels could not be fetched.
	/// </summary>
	SourceUnreachable,

	/// <summary>
	/// The sector map of parking.brussels could not be fetched.
	/// </summary>
	SectorMapUnreachable,

	/// <summary>
	/// The official house numbers could not be fetched. Argument: the rules of the street.
	/// </summary>
	AddressesUnreachable,

	/// <summary>
	/// The reserved parking spaces could not be checked.
	/// </summary>
	ReservedSpacesUnreachable,

	/// <summary>
	/// The roadworks could not be checked.
	/// </summary>
	RoadworksUnreachable,

	/// <summary>
	/// The paid hours could not be checked and the app assumes they apply.
	/// </summary>
	PaidHoursUnreachable,
	#endregion

	#region Zones
	/// <summary>
	/// The street has no parking rules. Argument: the street.
	/// </summary>
	FreeZone,

	/// <summary>
	/// The street is an event zone. Argument: the street.
	/// </summary>
	EventZone,

	/// <summary>
	/// The street is a pay zone where residents' cards are not valid. Arguments: the street and the colour.
	/// </summary>
	PayZone,

	/// <summary>
	/// The street is a reserved zone. Arguments: the street and the reserved use.
	/// </summary>
	ReservedZone,

	/// <summary>
	/// The reserved use of a zone whose rule has no name.
	/// </summary>
	ReservedUseDefault,

	/// <summary>
	/// The rules of the zone could not be checked. Arguments: the street and the colour.
	/// </summary>
	ZoneRulesUnchecked,

	/// <summary>
	/// The hint to pay at the meter or with an app.
	/// </summary>
	PayHint,

	/// <summary>
	/// The hint to put the parking disc in a blue zone.
	/// </summary>
	DiscHint,

	/// <summary>
	/// Two reasons one after the other. Arguments: the first and the second reason.
	/// </summary>
	Then,
	#endregion

	#region Card scope
	/// <summary>
	/// A place followed by a reason. Arguments: the street and the reason.
	/// </summary>
	PlaceWithReason,

	/// <summary>
	/// A place the card does not cover, followed by a reason. Arguments: the street and the reason.
	/// </summary>
	NotCoveredByScope,

	/// <summary>
	/// The place is in a border zone of the card. Argument: the name of the zone.
	/// </summary>
	BorderZone,

	/// <summary>
	/// The place is in another municipality than the card's. Arguments: the municipality of the place and the one of the card.
	/// </summary>
	OtherMunicipality,

	/// <summary>
	/// The card is valid in the whole municipality. Argument: the municipality.
	/// </summary>
	WholeMunicipality,

	/// <summary>
	/// The card is valid in all blue zones of the municipality. Argument: the municipality.
	/// </summary>
	BlueZonesOfMunicipality,

	/// <summary>
	/// The note of a municipality whose card cannot be checked automatically. Argument: the note key of the municipality, which names the text; an unknown or empty key has no text.
	/// </summary>
	MunicipalityNote,

	/// <summary>
	/// The user has to choose the areas printed on the card.
	/// </summary>
	ChooseMailles,

	/// <summary>
	/// The rules of the municipality are not known.
	/// </summary>
	UnknownMunicipalityRules,

	/// <summary>
	/// The place is in an area of the card. Argument: the name of the area.
	/// </summary>
	InArea,

	/// <summary>
	/// The place is at the limit of an area of the card. Argument: the name of the area.
	/// </summary>
	AtAreaLimit,

	/// <summary>
	/// The place is outside the areas of the card.
	/// </summary>
	OutsideAreas,
	#endregion

	#region Street lists
	/// <summary>
	/// The street list of the sector is not available.
	/// </summary>
	SectorListUnavailable,

	/// <summary>
	/// The street is not in the sector. Arguments: the street, its municipality and the sector.
	/// </summary>
	NotInSector,

	/// <summary>
	/// The street is in the sector only with a tolerance code the card does not have. Arguments: as <see cref="NotInSector"/>.
	/// </summary>
	NotInSectorTolerance,

	/// <summary>
	/// The card covers the whole street. Argument: the street.
	/// </summary>
	WholeStreet,

	/// <summary>
	/// The street is in the sector only under a condition. Arguments: the street and the condition.
	/// </summary>
	StreetCondition,

	/// <summary>
	/// The card covers only part of the street. Arguments: the street and the rules.
	/// </summary>
	PartOfStreet,

	/// <summary>
	/// In front of a number, the side is in the sector only under a condition. Arguments: the street, the number and the condition.
	/// </summary>
	InFrontCondition,

	/// <summary>
	/// In front of a number the card does not cover. Arguments: the street, the number and the rules.
	/// </summary>
	InFrontNotCovered,

	/// <summary>
	/// In front of a number the card covers. Arguments: the street and the number.
	/// </summary>
	InFrontCovered,

	/// <summary>
	/// In front of a number a tolerance agreement covers. Arguments: the street, the number and the agreement.
	/// </summary>
	InFrontCoveredBy,

	/// <summary>
	/// The place is at a limit between covered and uncovered numbers. Arguments: the street, the covered and the uncovered numbers.
	/// </summary>
	AtLimit,
	#endregion

	#region Notes
	/// <summary>
	/// The user stands on a reserved space. Arguments: the reservation and the reason of the zone decision.
	/// </summary>
	ReservedSpace,

	/// <summary>
	/// The space is limited in time and the card does not extend it. Argument: the reservation.
	/// </summary>
	TimeLimitedSpace,

	/// <summary>
	/// A reserved space is near. Arguments: the reservation and the distance in metres.
	/// </summary>
	ReservedSpaceNearby,

	/// <summary>
	/// Roadworks at the place. Arguments: the title, the place part and the end part.
	/// </summary>
	Roadworks,

	/// <summary>
	/// The place part of the roadworks note. Argument: the place.
	/// </summary>
	RoadworksPlace,

	/// <summary>
	/// The end part of the roadworks note. Argument: the date.
	/// </summary>
	RoadworksUntil,

	/// <summary>
	/// The decision that applies during the paid hours. Argument: the reason of the decision.
	/// </summary>
	DuringPaidHours,

	/// <summary>
	/// Parking is free right now. Arguments: what applies, the schedule, the holiday part and the next start part.
	/// </summary>
	NoNeedToPay,

	/// <summary>
	/// The words "the parking disc".
	/// </summary>
	TheParkingDisc,

	/// <summary>
	/// The words "paid parking".
	/// </summary>
	PaidParking,

	/// <summary>
	/// The part of the free-now sentence for public holidays.
	/// </summary>
	NotOnHolidays,

	/// <summary>
	/// The part of the free-now sentence that says when payment starts again. Argument: the moment.
	/// </summary>
	StartsAgain,
	#endregion

	#region Cards and lists
	/// <summary>
	/// The official list changed. No argument.
	/// </summary>
	OfficialListChanged,

	/// <summary>
	/// The official list changed on a date. Argument: the date as the City sent it.
	/// </summary>
	OfficialListChangedOn,

	/// <summary>
	/// The official list could not be confirmed unchanged.
	/// </summary>
	OfficialListUnverified,

	/// <summary>
	/// No parking card is set up yet, in the words of the card screen.
	/// </summary>
	NoCardYet,

	/// <summary>
	/// The card is not valid yet. Argument: the first day.
	/// </summary>
	CardNotValidYet,

	/// <summary>
	/// The card has expired. Argument: the last day.
	/// </summary>
	CardExpired,
	#endregion

	#region Phone
	/// <summary>
	/// The app has no GPS position.
	/// </summary>
	NoPosition,

	/// <summary>
	/// An unexpected error stopped the work.
	/// </summary>
	UnexpectedError,

	/// <summary>
	/// Saved data could not be read. Argument: the message of the failure, which the phone writes in its language later.
	/// </summary>
	SavedDataUnreadable,

	/// <summary>
	/// The title the roadworks note shows when the source gives none.
	/// </summary>
	RoadworksDefaultTitle,

	/// <summary>
	/// The title the roadworks note shows for a traffic event when the source gives none.
	/// </summary>
	EventDefaultTitle,

	/// <summary>
	/// The answer of a shared car, without a rule that names hours.
	/// </summary>
	SharedAnswer,

	/// <summary>
	/// The answer of a shared car during paid hours; the argument is when they end.
	/// </summary>
	SharedPaidUntil,

	/// <summary>
	/// The answer of a shared car outside paid hours; the argument is when they start again.
	/// </summary>
	SharedAnswerNext,

	/// <summary>
	/// A caution of a shared car: roadworks or an event.
	/// </summary>
	SharedRoadworks,

	/// <summary>
	/// A caution of a shared car: a reserved space near it.
	/// </summary>
	SharedReservedNearby,

	/// <summary>
	/// The shared car could not be checked.
	/// </summary>
	SharedNotChecked,
	#endregion
}
