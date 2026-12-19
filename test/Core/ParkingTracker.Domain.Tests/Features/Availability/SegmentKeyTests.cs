using ParkingTracker.Domain.Features.Availability.Services;

namespace ParkingTracker.Domain.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SegmentKey"/>: the key is a short, lowercase hexadecimal hash that depends on the area, the
///              street and the ordinal, never on the spelling of the street, and refuses an empty street or a zero ordinal.
/// </summary>
public sealed class SegmentKeyTests
{
	#region Create Tests
	/// <summary>
	/// Verifies that the same area, street and ordinal always give the same key of 16 lowercase hexadecimal characters.
	/// </summary>
	[Fact]
	public void Create_SameInput_ShouldGiveTheSameShortHexadecimalKey()
	{
		var first = SegmentKey.Create("ixelles", "rue du bailli", 3);
		var second = SegmentKey.Create("ixelles", "rue du bailli", 3);

		first.Should().Be(second);
		first.Should().MatchRegex("^[0-9a-f]{16}$");
		first.Length.Should().Be(SegmentKey.Length);
	}

	/// <summary>
	/// Verifies that a change of the area, the street or the ordinal changes the key.
	/// </summary>
	[Fact]
	public void Create_ChangedPart_ShouldGiveAnotherKey()
	{
		var key = SegmentKey.Create("ixelles", "rue du bailli", 3);

		SegmentKey.Create("uccle", "rue du bailli", 3).Should().NotBe(key);
		SegmentKey.Create("ixelles", "rue faider", 3).Should().NotBe(key);
		SegmentKey.Create("ixelles", "rue du bailli", 4).Should().NotBe(key);
	}

	/// <summary>
	/// Verifies that a blank area or street, or an ordinal under 1, is refused.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="street">The street.</param>
	/// <param name="ordinal">The ordinal.</param>
	[Theory]
	[InlineData("", "rue faider", 1)]
	[InlineData("ixelles", " ", 1)]
	[InlineData("ixelles", "rue faider", 0)]
	public void Create_BlankPartOrOrdinalUnderOne_ShouldBeRefused(string area, string street, int ordinal)
	{
		var act = () => SegmentKey.Create(area, street, ordinal);

		act.Should().Throw<ArgumentException>();
	}
	#endregion

	#region Street Tests
	/// <summary>
	/// Verifies that the street name ignores case, accents and punctuation, so a new spelling upstream keeps the key.
	/// </summary>
	[Fact]
	public void StreetOf_OtherSpelling_ShouldGiveTheSameName()
	{
		SegmentKey.StreetOf("Avenue d'Auderghem", "Oudergemlaan").Should().Be(SegmentKey.StreetOf("AVENUE D’AUDERGHEM", null));
		SegmentKey.StreetOf("Rue de l'Étuve", null).Should().Be(SegmentKey.StreetOf("rue de l etuve", null));
	}

	/// <summary>
	/// Verifies that a surface without a French name is named by its Dutch name, and one without any name has no street.
	/// </summary>
	[Fact]
	public void StreetOf_NoFrenchName_ShouldFallBackToTheDutchName()
	{
		SegmentKey.StreetOf(" ", "Jubelpark").Should().Be("jubelpark");
		SegmentKey.StreetOf(null, " ").Should().BeEmpty();
	}
	#endregion
}
