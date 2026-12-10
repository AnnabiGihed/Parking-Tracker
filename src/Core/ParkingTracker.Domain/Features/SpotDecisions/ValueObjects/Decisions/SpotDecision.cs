using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects;

namespace ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The answer to "may I park here with my card?": a verdict with its headline, an explanation in plain text,
///              notes about reserved spaces and roadworks, and the tariff of the zone. The texts are the English sentences of
///              the first version of the app, without markup.
/// </summary>
/// <param name="Verdict">The headline answer.</param>
/// <param name="Detail">The explanation.</param>
/// <param name="Notes">Extra remarks, most important first; empty when there are none.</param>
/// <param name="Tariff">The tariff of the zone as one line, or <see langword="null"/> when unknown.</param>
/// <param name="Zone">The street surface and rule the answer is based on, or <see langword="null"/> when none was found.</param>
/// <param name="ReservedSpace">The reserved space you are standing on, for <see cref="Verdict.Reserved"/>; otherwise <see langword="null"/>.</param>
public sealed record SpotDecision(
	Verdict Verdict,
	string Detail,
	IReadOnlyList<string> Notes,
	string? Tariff,
	ZoneReading? Zone,
	ReservedSpace? ReservedSpace)
{
	#region Constants
	/// <summary>
	/// The explanation of the answer "can't verify" when the device is offline.
	/// </summary>
	public const string OfflineDetail = "No internet connection. The app only answers with live data.";

	/// <summary>
	/// The explanation of the answer "can't verify" when the connection was lost while the app was open.
	/// </summary>
	public const string ConnectionLostDetail = "Internet connection lost. The app only answers with live data.";

	/// <summary>
	/// The explanation of the answer "can't verify" when no parking card is set up.
	/// </summary>
	public const string NoCardDetail = "Add your residents' parking card first (Menu > Account > Parking card).";

	/// <summary>
	/// The explanation of the answer "can't verify" when the point is not on a street with parking rules, for example the address
	/// point of a building.
	/// </summary>
	public const string OffStreetDetail = "This point is not on a street with parking rules. Put the pin on the street, where you park.";
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the answer is "can't verify" because there is no network, so that a new try can help.
	/// </summary>
	public bool IsOffline => Verdict == Verdict.CantVerify && Detail is OfflineDetail or ConnectionLostDetail;

	/// <summary>
	/// Gets a value indicating whether the answer is "can't verify" because the point is not on a street, so that moving the point can help.
	/// </summary>
	public bool IsOffStreet => Verdict == Verdict.CantVerify && string.Equals(Detail, OffStreetDetail, StringComparison.Ordinal);

	/// <summary>
	/// Gets the headline shown to the user, for example <c>FREE ✓</c> or <c>PAY</c>.
	/// </summary>
	public string Title => Verdict switch
	{
		Verdict.Free => "FREE ✓",
		Verdict.FreeNow => "FREE NOW",
		Verdict.Pay => "PAY",
		Verdict.Reserved => "RESERVED",
		Verdict.TimeLimited => "TIME LIMITED",
		Verdict.ParkingDisc => "PARKING DISC",
		Verdict.CheckNumber => "CHECK THE NUMBER",
		Verdict.CheckCard => "CHECK YOUR CARD",
		Verdict.CheckSigns => "CHECK THE SIGNS",
		_ => "CAN'T VERIFY",
	};

	/// <summary>
	/// Gets the friendly headline of the answer, for example <c>Paid parking</c>: the line shown in the status block, saved with a
	/// parked car and used as the title of the parking alert. A verdict without a friendly headline keeps its <see cref="Title"/>.
	/// </summary>
	public string Headline => Verdict switch
	{
		Verdict.Free => "Free for you here",
		Verdict.FreeNow => "Free for everyone right now",
		Verdict.Pay => "Paid parking",
		Verdict.Reserved => "Reserved space",
		Verdict.CheckNumber => "Check the house number",
		Verdict.TimeLimited => "Time-limited parking",
		Verdict.ParkingDisc => "Blue zone: use your disc",
		Verdict.CantVerify => "Can't verify right now",
		_ => Title,
	};

	/// <summary>
	/// Gets the colour of the answer: green for free, red for pay, grey for everything uncertain.
	/// </summary>
	public SpotStatus Status => Verdict switch
	{
		Verdict.Free or Verdict.FreeNow => SpotStatus.Free,
		Verdict.Pay or Verdict.Reserved => SpotStatus.Pay,
		_ => SpotStatus.Unknown,
	};
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates an answer without notes and tariff.
	/// </summary>
	/// <param name="verdict">Headline answer of the decision.</param>
	/// <param name="detail">Explanation shown to the user.</param>
	/// <param name="zone">The street surface and rule the answer is based on, or <see langword="null"/>.</param>
	/// <returns>Decision carrying the verdict and the detail.</returns>
	public static SpotDecision Create(Verdict verdict, string detail, ZoneReading? zone = null)
	{
		return new SpotDecision(verdict, detail, [], null, zone, null);
	}

	/// <summary>
	/// Creates the answer "can't verify".
	/// </summary>
	/// <param name="detail">Why the answer could not be confirmed.</param>
	/// <param name="zone">The street surface and rule found so far, or <see langword="null"/>.</param>
	/// <returns>Decision stating that the spot could not be verified.</returns>
	public static SpotDecision CantVerify(string detail, ZoneReading? zone = null)
	{
		return Create(Verdict.CantVerify, detail, zone);
	}
	#endregion
}
