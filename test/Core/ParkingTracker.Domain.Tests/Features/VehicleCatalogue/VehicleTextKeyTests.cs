using ParkingTracker.Domain.Features.VehicleCatalogue.Services;

namespace ParkingTracker.Domain.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="VehicleTextKey"/>: diacritics, case, punctuation runs, the compact key and empty input.
/// </summary>
public sealed class VehicleTextKeyTests
{
	#region Text Key Tests
	/// <summary>
	/// Verifies the text key of the spellings that the sources use.
	/// </summary>
	/// <param name="text">The raw text.</param>
	/// <param name="expected">The expected text key.</param>
	[Theory]
	[InlineData("Škoda", "SKODA")]
	[InlineData("Citroën", "CITROEN")]
	[InlineData("Mercedes-Benz", "MERCEDES BENZ")]
	[InlineData("Lynk & Co", "LYNK CO")]
	[InlineData("ID.3", "ID 3")]
	[InlineData("ID 3", "ID 3")]
	[InlineData("  Opel / Vauxhall ", "OPEL VAUXHALL")]
	[InlineData("--Golf--  GTI!!", "GOLF GTI")]
	[InlineData("e-tron GT", "E TRON GT")]
	public void Create_Spelling_ShouldFoldToTheTextKey(string text, string expected)
	{
		VehicleTextKey.Create(text).Should().Be(expected);
	}

	/// <summary>
	/// Golden test: pins the key of a mixed sample, with the ligatures and letters that decomposition leaves alone (ß, Æ, Ø, Ł, Þ, ı), the ﬁ
	/// ligature, fullwidth letters and digits, a combining mark, and a letter outside the basic plane.
	/// </summary>
	[Fact]
	public void Create_MixedSample_ShouldMatchTheGoldenKey()
	{
		const string sample = "Straße Æon Øre Łódź Þor ıs ﬁnal ＡＢＣ１２３ e\u0301 \U00010428x \U0001D400";

		VehicleTextKey.Create(sample).Should().Be("STRASSE AEON ORE LODZ THOR IS FINAL ABC123 E \U00010400X A");
	}

	/// <summary>
	/// Verifies each explicit fold in both cases.
	/// </summary>
	/// <param name="text">The raw text.</param>
	/// <param name="expected">The expected text key.</param>
	[Theory]
	[InlineData("ß", "SS")]
	[InlineData("ẞ", "SS")]
	[InlineData("æ", "AE")]
	[InlineData("Œ", "OE")]
	[InlineData("œ", "OE")]
	[InlineData("ø", "O")]
	[InlineData("đ", "D")]
	[InlineData("Đ", "D")]
	[InlineData("ł", "L")]
	[InlineData("þ", "TH")]
	[InlineData("ı", "I")]
	public void Create_FoldedLetter_ShouldGiveItsPlainForm(string text, string expected)
	{
		VehicleTextKey.Create(text).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a letter outside the basic plane is kept in upper case and that a broken surrogate is a separator, not an exception.
	/// </summary>
	[Fact]
	public void Create_SurrogatesAndBrokenSurrogates_ShouldKeepTheLetterAndNotThrow()
	{
		VehicleTextKey.Create("\U00010428").Should().Be("\U00010400");
		VehicleTextKey.Create("A\uD800B").Should().Be("A B");
	}

	/// <summary>
	/// Verifies that missing, empty, blank and punctuation-only text gives an empty key.
	/// </summary>
	/// <param name="text">The raw text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("-- & --")]
	public void Create_NoLetterOrDigit_ShouldGiveAnEmptyKey(string? text)
	{
		VehicleTextKey.Create(text).Should().BeEmpty();
		VehicleTextKey.Compact(text).Should().BeEmpty();
	}
	#endregion

	#region Compact Key Tests
	/// <summary>
	/// Verifies that spellings that differ only in punctuation and spaces meet in the compact key.
	/// </summary>
	/// <param name="text">The raw text.</param>
	/// <param name="expected">The expected compact key.</param>
	[Theory]
	[InlineData("ID.3", "ID3")]
	[InlineData("ID 3", "ID3")]
	[InlineData("id3", "ID3")]
	[InlineData("Mercedes-Benz", "MERCEDESBENZ")]
	[InlineData("Lynk & Co", "LYNKCO")]
	public void Compact_Spelling_ShouldRemoveTheSpaces(string text, string expected)
	{
		VehicleTextKey.Compact(text).Should().Be(expected);
	}
	#endregion
}
