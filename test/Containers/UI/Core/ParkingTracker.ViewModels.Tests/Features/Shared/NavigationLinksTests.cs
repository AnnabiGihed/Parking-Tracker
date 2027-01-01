using System.Globalization;
using System.Xml.Linq;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.Shared.Navigation;

namespace ParkingTracker.ViewModels.Tests.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="NavigationLinks"/>: the addresses of the first version of the app, the
///              payment applications and their packages in the Android manifest, the six-decimal positions, the renewal e-mail and the website of the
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
	/// Verifies the payment applications: their names, packages, store pages and websites.
	/// </summary>
	[Fact]
	public void PayApps_List_ShouldHoldEasyParkAndSeety()
	{
		NavigationLinks.PayApps.Select(app => app.Name).Should().Equal("EasyPark", "Seety");
		NavigationLinks.PayApps.Select(app => app.StorePage.OriginalString).Should().Equal("market://details?id=net.easypark.android", "market://details?id=com.sparks");
		NavigationLinks.PayApps.Select(app => app.Website.Host).Should().Equal("www.easypark.com", "seety.co");
	}

	/// <summary>
	/// Verifies that the Android manifest declares every payment application, because Android 11 and later hide an undeclared one and
	/// its button would always open the store.
	/// </summary>
	[Fact]
	public void PayApps_Packages_ShouldBeDeclaredInTheAndroidManifest()
	{
		XNamespace android = "http://schemas.android.com/apk/res/android";
		var manifest = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "Containers", "UI", "Hosting", "ParkingTracker.App", "Platforms", "Android", "AndroidManifest.xml"));

		var declared = manifest.Descendants("queries").Elements("package").Select(package => package.Attribute(android + "name")?.Value);

		declared.Should().BeEquivalentTo(NavigationLinks.PayApps.Select(app => app.PackageName));
	}

	/// <summary>
	/// Verifies the renewal e-mail without a number.
	/// </summary>
	[Fact]
	public void Renewal_WithoutNumber_ShouldKeepTheAddressOfTheFirstVersion()
	{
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

	#region Private Helpers
	/// <summary>
	/// Finds the root of the repository above the test output.
	/// </summary>
	/// <returns>The full path of the folder that holds the solution.</returns>
	private static string RepositoryRoot()
	{
		var folder = new DirectoryInfo(AppContext.BaseDirectory);
		while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ParkingTracker.slnx")))
		{
			folder = folder.Parent;
		}

		return folder?.FullName ?? throw new DirectoryNotFoundException("ParkingTracker.slnx was not found above the test output.");
	}
	#endregion
}
