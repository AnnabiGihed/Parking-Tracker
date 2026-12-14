using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="PlacesEditor"/> (ADR-0043): every change leaves the other parts as they were, the identifier of a
///              favourite is the one the server was given, a missing favourite is not found, and the 51st favourite is refused.
/// </summary>
public sealed class PlacesEditorTests
{
	#region Static Instances
	/// <summary>
	/// The moment of the changes.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
	#endregion

	#region Change Tests
	/// <summary>
	/// Verifies that setting and clearing the home and the work place leaves the other part alone.
	/// </summary>
	[Fact]
	public void Apply_SettingAndClearingHomeAndWork_ShouldChangeOnlyThatPart()
	{
		var withHome = PlacesEditor.Apply(StoredPlaces.Empty, new PlacesChange.SetHome(Place("Home")), Now, Guid.NewGuid()).Value;
		var withBoth = PlacesEditor.Apply(withHome, new PlacesChange.SetWork(Place("Work")), Now, Guid.NewGuid()).Value;
		var withoutHome = PlacesEditor.Apply(withBoth, new PlacesChange.ClearHome(), Now, Guid.NewGuid()).Value;

		withBoth.Places.Home!.Label.Should().Be("Home");
		withBoth.Places.Work!.Label.Should().Be("Work");
		withoutHome.Places.Home.Should().BeNull();
		withoutHome.HomeAt.Should().BeNull();
		withoutHome.Places.Work!.Label.Should().Be("Work");
		withoutHome.WorkAt.Should().Be(Now);
	}

	/// <summary>
	/// Verifies that a favourite is added with the identifier it was given, replaced in place and removed.
	/// </summary>
	[Fact]
	public void Apply_AddReplaceAndRemoveFavourite_ShouldKeepTheIdentifier()
	{
		var first = Guid.NewGuid();
		var second = Guid.NewGuid();
		var added = PlacesEditor.Apply(StoredPlaces.Empty, new PlacesChange.AddFavourite(Place("Gym")), Now, first).Value;
		added = PlacesEditor.Apply(added, new PlacesChange.AddFavourite(Place("Pool")), Now, second).Value;

		var replaced = PlacesEditor.Apply(added, new PlacesChange.ReplaceFavourite(first, Place("Gym 2")), Now, Guid.NewGuid()).Value;
		var removed = PlacesEditor.Apply(replaced, new PlacesChange.RemoveFavourite(first), Now, Guid.NewGuid()).Value;

		replaced.Places.Favourites.Select(favourite => (favourite.Id, favourite.Label)).Should().Equal((first, "Gym 2"), (second, "Pool"));
		removed.Places.Favourites.Should().ContainSingle().Which.Id.Should().Be(second);
	}

	/// <summary>
	/// Verifies that replacing or removing a favourite that is not there is not found.
	/// </summary>
	[Fact]
	public void Apply_UnknownFavourite_ShouldFailAsNotFound()
	{
		var replace = PlacesEditor.Apply(StoredPlaces.Empty, new PlacesChange.ReplaceFavourite(Guid.NewGuid(), Place("X")), Now, Guid.NewGuid());
		var remove = PlacesEditor.Apply(StoredPlaces.Empty, new PlacesChange.RemoveFavourite(Guid.NewGuid()), Now, Guid.NewGuid());

		replace.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
		remove.Error.Should().Be(AccountResourceErrors.FavouriteNotFound);
	}

	/// <summary>
	/// Verifies that the favourite after the 50th is refused as a validation error.
	/// </summary>
	[Fact]
	public void Apply_AddingTheFiftyFirstFavourite_ShouldFail()
	{
		var current = StoredPlaces.Empty;
		for (var index = 0; index < PlacesEditor.MaximumFavourites; index++)
		{
			current = PlacesEditor.Apply(current, new PlacesChange.AddFavourite(Place("F" + index)), Now, Guid.NewGuid()).Value;
		}

		var result = PlacesEditor.Apply(current, new PlacesChange.AddFavourite(Place("One too many")), Now, Guid.NewGuid());

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(AccountResourceErrors.TooManyFavourites);
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a place.
	/// </summary>
	/// <param name="label">The label.</param>
	/// <returns>The place.</returns>
	private static PlaceDocument Place(string label)
	{
		return new PlaceDocument(label, 50.84, 4.35, null);
	}
	#endregion
}
