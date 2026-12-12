using ParkingTracker.RefreshJobs.Features.CitySectors;

namespace ParkingTracker.RefreshJobs.Tests.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="CitySideRule"/>, the port of <c>clean_value</c> of the Python builder (ADR-0043 step 11): each kind
///              of cell of a City document gives the rule the phone reads, and anything that is not plain numbers asks to check the signs.
/// </summary>
public sealed class CitySideRuleTests
{
	#region Clean Tests
	/// <summary>
	/// Verifies the rule each kind of cell gives.
	/// </summary>
	/// <param name="cell">The text of the cell.</param>
	/// <param name="expected">The rule.</param>
	[Theory]
	[InlineData("", "")]
	[InlineData("  /  ", "")]
	[InlineData("impair", "")]
	[InlineData("Pairs", "")]
	[InlineData("hors", "hors")]
	[InlineData("hors / buiten zone", "hors")]
	[InlineData("HORS zone", "hors")]
	[InlineData("7-15", "7-15")]
	[InlineData("7 - 15", "7-15")]
	[InlineData("1A-3", "1A-3")]
	[InlineData("17-57 b", "17-57b")]
	[InlineData("59 à fin", "59 à fin")]
	[InlineData("59 a fin / tot einde", "59 à fin")]
	[InlineData("12", "12")]
	[InlineData("1-13 et 20-30", "1-13 et 20-30")]
	[InlineData("7, 8 & 9", "7 et 8 et 9")]
	[InlineData("2 jusqu'au Pont", "check: 2 jusqu'au Pont")]
	[InlineData("côté parc", "check: côté parc")]
	public void Clean_ACell_ShouldGiveTheRuleOfThePhone(string cell, string expected)
	{
		CitySideRule.Clean(cell).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a missing cell is refused.
	/// </summary>
	[Fact]
	public void Clean_WithoutACell_ShouldThrow()
	{
		var clean = () => CitySideRule.Clean(null!);

		clean.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Predicate Tests
	/// <summary>
	/// Verifies which rules are conditions in words.
	/// </summary>
	/// <param name="rule">The rule.</param>
	/// <param name="expected">Whether it is a condition in words.</param>
	[Theory]
	[InlineData("check: côté parc", true)]
	[InlineData("1-13", false)]
	[InlineData("", false)]
	public void IsCheck_ARule_ShouldTellAConditionInWords(string rule, bool expected)
	{
		CitySideRule.IsCheck(rule).Should().Be(expected);
	}

	/// <summary>
	/// Verifies which rules list three or more numbers.
	/// </summary>
	/// <param name="rule">The rule.</param>
	/// <param name="expected">Whether it is a mixed list.</param>
	[Theory]
	[InlineData("7 et 8 et 9", true)]
	[InlineData("7 et 8", false)]
	[InlineData("7-15", false)]
	[InlineData("7a et 8 et 9b et 10", true)]
	public void IsMixedList_ARule_ShouldTellThreeOrMoreNumbers(string rule, bool expected)
	{
		CitySideRule.IsMixedList(rule).Should().Be(expected);
	}
	#endregion
}
