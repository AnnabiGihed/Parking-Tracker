using System.Text;
using ParkingTracker.ShadowCompare.Features.Points;

namespace ParkingTracker.ShadowCompare.Tests.Features;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Proves the committed points file loads and is valid, and that a bad file is refused.
/// </summary>
public sealed class ShadowPointCatalogTests
{
	#region Tests
	/// <summary>
	/// The committed file loads, holds about forty points, unique ids and coordinates inside the Bruxelles box.
	/// </summary>
	[Fact]
	public void LoadEmbedded_ShouldHoldValidPoints()
	{
		var points = ShadowPointCatalog.LoadEmbedded();
		points.Should().HaveCountGreaterThanOrEqualTo(30);
		points.Select(point => point.Id).Should().OnlyHaveUniqueItems();
		points.Should().OnlyContain(point => point.Latitude >= ShadowPointCatalog.MinimumLatitude && point.Latitude <= ShadowPointCatalog.MaximumLatitude
			&& point.Longitude >= ShadowPointCatalog.MinimumLongitude && point.Longitude <= ShadowPointCatalog.MaximumLongitude);
	}

	/// <summary>
	/// A point outside the box is refused.
	/// </summary>
	[Fact]
	public void Parse_WithAPointOutsideTheBox_ShouldThrow()
	{
		var act = () => ShadowPointCatalog.Parse(Json("""{"points":[{"id":"a","description":"d","latitude":48.0,"longitude":4.3,"sector":null}]}"""));
		act.Should().Throw<InvalidOperationException>().WithMessage("*outside*");
	}

	/// <summary>
	/// A repeated id is refused.
	/// </summary>
	[Fact]
	public void Parse_WithARepeatedId_ShouldThrow()
	{
		var act = () => ShadowPointCatalog.Parse(Json("""{"points":[{"id":"a","description":"d","latitude":50.84,"longitude":4.36},{"id":"a","description":"d","latitude":50.85,"longitude":4.37}]}"""));
		act.Should().Throw<InvalidOperationException>().WithMessage("*repeated*");
	}

	/// <summary>
	/// An empty file and a file that is not JSON are refused.
	/// </summary>
	[Fact]
	public void Parse_WithNoPointOrBadJson_ShouldThrow()
	{
		var empty = () => ShadowPointCatalog.Parse(Json("""{"points":[]}"""));
		var bad = () => ShadowPointCatalog.Parse(Json("{"));
		empty.Should().Throw<InvalidOperationException>();
		bad.Should().Throw<InvalidOperationException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a stream of a text.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The stream.</returns>
	private static MemoryStream Json(string text) => new(Encoding.UTF8.GetBytes(text));
	#endregion
}
