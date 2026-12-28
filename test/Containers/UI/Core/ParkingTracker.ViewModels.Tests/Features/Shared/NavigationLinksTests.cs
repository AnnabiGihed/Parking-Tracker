using System.Globalization;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.Shared.Navigation;

namespace ParkingTracker.ViewModels.Tests.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="NavigationLinks"/>: the addresses of the first version of the app, the
///              six-decimal positions, the renewal e-mail and the website of the
///              low-emission zone in the language of the screen.
/// </summary>
public sealed class NavigationLinksTests
{
	#region Static Instances
	/// <summary>
	/// The place the tests navigate to.
	/// </summary>
	private static readonly GeoPoint Place = new(50.825, 4.3606);
	#endregion

	#region Link Tests
	/// <summary>
	/// Verifies the Waze and Google Maps addresses.
	/// </summary>
	[Fact]
	public void Links_Place_ShouldKeepTheAddressesOfTheFirstVersion()
	{
		NavigationLinks.Waze(Place).AbsoluteUri.Should().Be("https://waze.com/ul?ll=50.825000,4.360600&navigate=yes");
		NavigationLinks.GoogleMapsDriving(Place).AbsoluteUri.Should().Be("https://www.google.com/maps/dir/?api=1&destination=50.825000,4.360600&travelmode=driving");
		NavigationLinks.GoogleMapsWalking(Place).AbsoluteUri.Should().Be("https://www.google.com/maps/dir/?api=1&destination=50.825000,4.360600&travelmode=walking");
	}

	/// <summary>
	/// Verifies the payment applications and the renewal e-mail without a number.
	/// </summary>
	[Fact]
	public void Links_PayAppsAndRenewal_ShouldKeepTheAddressesOfTheFirstVersion()
	{
		NavigationLinks.PayApps.Select(app => app.Name).Should().Equal("4411", "EasyPark", "Seety");
		NavigationLinks.PayApps.Select(app => app.Address.Host).Should().Equal("www.4411.io", "www.easypark.com", "seety.co");
		NavigationLinks.Renewal(null).AbsoluteUri.Should().Be("mailto:circulation.dem@brucity.be?subject=Renouvellement%20carte%20riverain%20");
	}

	/// <summary>
	/// Verifies the website of the low-emission zone: the page of the language, or the home page for a language the site lacks.
	/// </summary>
	/// <param name="language">The language of the screen.</param>
	/// <param name="address">The expected address.</param>
	[Theory]
	[InlineData("fr-BE", "https://www.lez.brussels/lez/fr")]
	[InlineData("nl", "https://www.lez.brussels/lez/nl")]
	[InlineData("en-GB", "https://www.lez.brussels/lez/en")]
	[InlineData("de", "https://www.lez.brussels/")]
	public void LowEmissionZone_Language_ShouldOpenItsPage(string language, string address)
	{
		NavigationLinks.LowEmissionZone(CultureInfo.GetCultureInfo(language)).AbsoluteUri.Should().Be(address);
	}
	#endregion
}
