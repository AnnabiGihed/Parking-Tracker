using ParkingTracker.Application.Features.SpotDecisions.Queries.FindNearbySpaces;

namespace ParkingTracker.Application.Tests.Features.SpotDecisions.Queries.FindNearbySpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="FindNearbySpacesQueryValidator"/>: coordinates out of range are rejected.
/// </summary>
public sealed class FindNearbySpacesQueryValidatorTests
{
	#region Validation Tests
	/// <summary>
	/// Verifies which coordinates are valid.
	/// </summary>
	/// <param name="latitude">The latitude.</param>
	/// <param name="longitude">The longitude.</param>
	/// <param name="valid">Whether the query is valid.</param>
	[Theory]
	[InlineData(50.8, 4.3, true)]
	[InlineData(91, 4.3, false)]
	[InlineData(50.8, -181, false)]
	public void Validate_Coordinates_ShouldMatchTheRanges(double latitude, double longitude, bool valid)
	{
		new FindNearbySpacesQueryValidator().Validate(new FindNearbySpacesQuery(latitude, longitude)).IsValid.Should().Be(valid);
	}
	#endregion
}
