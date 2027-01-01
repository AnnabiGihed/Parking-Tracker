using System.Globalization;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.ViewModels.Features.Shared.Navigation;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Builds the addresses the screen opens outside the app: Waze, Google Maps for driving and walking, the payment
///              applications, the website of the low-emission zone and the e-mail to renew a card. The addresses are the ones of the first version of the app.
/// </summary>
public static class NavigationLinks
{
	#region Constants
	/// <summary>
	/// The website of EasyPark.
	/// </summary>
	private const string EasyParkAddress = "https://www.easypark.com";

	/// <summary>
	/// The website of Seety.
	/// </summary>
	private const string SeetyAddress = "https://seety.co";

	/// <summary>
	/// The package name of the EasyPark application, as on its Google Play page.
	/// </summary>
	private const string EasyParkPackage = "net.easypark.android";

	/// <summary>
	/// The package name of the Seety application, as on its Google Play page.
	/// </summary>
	private const string SeetyPackage = "com.sparks";

	/// <summary>
	/// The official website of the Brussels low-emission zone.
	/// </summary>
	private const string LowEmissionZoneAddress = "https://www.lez.brussels/";

	/// <summary>
	/// The e-mail address of the City of Brussels service that renews residents' cards.
	/// </summary>
	public const string RenewalAddress = "circulation.dem@brucity.be";
	#endregion

	#region Static Instances
	/// <summary>
	/// The payment applications offered on a paid spot, in the order they are shown.
	/// </summary>
	public static readonly IReadOnlyList<PayApp> PayApps =
	[
		new("EasyPark", EasyParkPackage, new Uri(EasyParkAddress)),
		new("Seety", SeetyPackage, new Uri(SeetyAddress)),
	];
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the Waze address that starts navigation to a place.
	/// </summary>
	/// <param name="destination">The place.</param>
	/// <returns>The Waze address.</returns>
	public static Uri Waze(GeoPoint destination) => new($"https://waze.com/ul?ll={Pair(destination)}&navigate=yes");

	/// <summary>
	/// Builds the Google Maps address that gives driving directions to a place.
	/// </summary>
	/// <param name="destination">The place.</param>
	/// <returns>The Google Maps address.</returns>
	public static Uri GoogleMapsDriving(GeoPoint destination) => new($"https://www.google.com/maps/dir/?api=1&destination={Pair(destination)}&travelmode=driving");

	/// <summary>
	/// Builds the Google Maps address that gives walking directions to a place.
	/// </summary>
	/// <param name="destination">The place.</param>
	/// <returns>The Google Maps address.</returns>
	public static Uri GoogleMapsWalking(GeoPoint destination) => new($"https://www.google.com/maps/dir/?api=1&destination={Pair(destination)}&travelmode=walking");

	/// <summary>
	/// Builds the address of the official website of the low-emission zone, in the language of the screen when the site has it.
	/// </summary>
	/// <param name="culture">The language of the screen.</param>
	/// <returns>The page in French, Dutch or English, or the home page for another language.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static Uri LowEmissionZone(CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		return culture.TwoLetterISOLanguageName is "fr" or "nl" or "en"
			? new Uri($"{LowEmissionZoneAddress}lez/{culture.TwoLetterISOLanguageName}")
			: new Uri(LowEmissionZoneAddress);
	}

	/// <summary>
	/// Builds the e-mail address that asks the City to renew a card.
	/// </summary>
	/// <param name="cardNumber">The card number, or <see langword="null"/> when none was entered.</param>
	/// <returns>The <c>mailto</c> address with the subject filled in.</returns>
	public static Uri Renewal(string? cardNumber)
	{
		return new Uri($"mailto:{RenewalAddress}?subject={Uri.EscapeDataString("Renouvellement carte riverain " + (cardNumber ?? string.Empty))}"); // not-user-text: the subject of an e-mail to the City, which is always written in French
	}

	/// <summary>
	/// Writes a position as <c>latitude,longitude</c> with six decimals, the precision of the first version of the app.
	/// </summary>
	/// <param name="point">The position.</param>
	/// <returns>The pair, for example <c>50.825000,4.360600</c>.</returns>
	public static string Pair(GeoPoint point)
	{
		return string.Create(CultureInfo.InvariantCulture, $"{point.Latitude:F6},{point.Longitude:F6}");
	}
	#endregion
}
