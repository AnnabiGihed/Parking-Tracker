using ParkingTracker.Application.Features.Cars.Services.Widget;

namespace ParkingTracker.Application.Tests.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarWidgetStreet"/>: what is removed from French and Dutch addresses and what stays.
/// </summary>
public sealed class CarWidgetStreetTests
{
	#region Street Tests
	/// <summary>
	/// Verifies that house numbers, boxes, postal codes and cities go, and that numbers in the name of a street stay.
	/// </summary>
	/// <param name="where">The words of the place.</param>
	/// <param name="expected">The street.</param>
	[Theory]
	[InlineData("Rue des Tilleuls Bleus", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12A", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12 A", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12 bis", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12-14", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12/3", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12 bte 4", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12 bus 4", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12, 1000 Bruxelles", "Rue des Tilleuls Bleus")]
	[InlineData("Rue des Tilleuls Bleus 12 1050 Ixelles", "Rue des Tilleuls Bleus")]
	[InlineData("12 Rue des Tilleuls Bleus, 1000 Bruxelles", "Rue des Tilleuls Bleus")]
	[InlineData("12, Rue des Tilleuls Bleus", "Rue des Tilleuls Bleus")]
	[InlineData("Lindebloesemstraat 7, 1030 Schaarbeek", "Lindebloesemstraat")]
	[InlineData("Lindebloesemstraat 7 bus 2", "Lindebloesemstraat")]
	[InlineData("Avenue du 11 Novembre 25", "Avenue du 11 Novembre")]
	[InlineData("Avenue du 11 Novembre", "Avenue du 11 Novembre")]
	[InlineData("Rue des 6 Jeunes Hommes 3", "Rue des 6 Jeunes Hommes")]
	[InlineData("Square du 21 Juillet 5", "Square du 21 Juillet")]
	[InlineData("11 Novemberlaan 4", "11 Novemberlaan")]
	[InlineData("1 Meistraat 3", "1 Meistraat")]
	[InlineData("21 Juliplein", "21 Juliplein")]
	[InlineData("11 Novembre", "11 Novembre")]
	[InlineData("12 Grand-Place", "Grand-Place")]
	[InlineData("12 Grote Markt", "Grote Markt")]
	[InlineData("12 Petite rue des Tilleuls Bleus", "Petite rue des Tilleuls Bleus")]
	[InlineData("12 bis Grand-Place", "Grand-Place")]
	[InlineData("7 Meiboomstraat", "Meiboomstraat")]
	[InlineData("Rue de 1830", "Rue de 1830")]
	public void From_Address_ShouldKeepTheStreetOnly(string where, string expected)
	{
		CarWidgetStreet.From(where).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a text that is not clearly a street gives nothing.
	/// </summary>
	/// <param name="where">The words of the place.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("12")]
	[InlineData("1000 Bruxelles")]
	[InlineData("50.8466, 4.3528")]
	[InlineData("50.84660 4.35280")]
	[InlineData("50°50'N 4°21'E")]
	[InlineData("Zone 7")]
	[InlineData("Secteur Nord")]
	[InlineData("Parking des Lilas")]
	public void From_NotAStreet_ShouldGiveNothing(string? where)
	{
		CarWidgetStreet.From(where).Should().BeEmpty();
	}
	#endregion
}
