using ParkingTracker.Domain.Features.VehicleCatalogue.Errors;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CatalogueVariantId"/>: the shape, the stability and the difference between keys, and the
///              check of a stored or received id.
/// </summary>
public sealed class CatalogueVariantIdTests
{
	#region Constants
	/// <summary>
	/// A variant key as the builder will write it.
	/// </summary>
	private const string Key = "tesla|MODEL3|electric|M|0|208|420";
	#endregion

	#region Derivation Tests
	/// <summary>
	/// Verifies that the id is the prefix and 16 lower-case hexadecimal characters.
	/// </summary>
	[Fact]
	public void FromVariantKey_Key_ShouldGiveThePrefixAnd16HexCharacters()
	{
		var id = CatalogueVariantId.FromVariantKey(Key).Value;

		id.Value.Should().MatchRegex("^v1-[0-9a-f]{16}$");
	}

	/// <summary>
	/// Verifies the id of a known key, so that a change of the hash or the encoding is caught: the SHA-256 of the text "abc" starts with ba7816bf8f01cfea.
	/// </summary>
	[Fact]
	public void FromVariantKey_KnownKey_ShouldMatchTheFirstBytesOfItsSha256()
	{
		CatalogueVariantId.FromVariantKey("abc").Value.Value.Should().Be("v1-ba7816bf8f01cfea");
	}

	/// <summary>
	/// Verifies the id of a key with letters outside ASCII, pinned to the SHA-256 of its UTF-8 bytes (039141056d963027...).
	/// </summary>
	[Fact]
	public void FromVariantKey_NonAsciiKey_ShouldMatchThePinnedSha256Prefix()
	{
		CatalogueVariantId.FromVariantKey("Škoda|élan|électrique|150").Value.Value.Should().Be("v1-039141056d963027");
	}

	/// <summary>
	/// Verifies that the decomposed and the precomposed forms of a key, and a key with surrounding spaces, give the same id.
	/// </summary>
	[Fact]
	public void FromVariantKey_DecomposedPrecomposedAndPaddedKeys_ShouldGiveTheSameId()
	{
		const string precomposed = "Škoda|élan|électrique|150";
		var decomposed = precomposed.Normalize(System.Text.NormalizationForm.FormD);

		decomposed.Should().NotBe(precomposed);
		CatalogueVariantId.FromVariantKey(decomposed).Value.Should().Be(CatalogueVariantId.FromVariantKey(precomposed).Value);
		CatalogueVariantId.FromVariantKey("  " + precomposed + "\t").Value.Should().Be(CatalogueVariantId.FromVariantKey(precomposed).Value);
	}

	/// <summary>
	/// Verifies that the same key always gives the same id.
	/// </summary>
	[Fact]
	public void FromVariantKey_SameKey_ShouldGiveTheSameId()
	{
		CatalogueVariantId.FromVariantKey(Key).Value.Should().Be(CatalogueVariantId.FromVariantKey(Key).Value);
	}

	/// <summary>
	/// Verifies that keys that differ give different ids.
	/// </summary>
	[Fact]
	public void FromVariantKey_DifferentKeys_ShouldGiveDifferentIds()
	{
		var first = CatalogueVariantId.FromVariantKey(Key).Value;
		var second = CatalogueVariantId.FromVariantKey(Key + "5").Value;

		first.Should().NotBe(second);
	}

	/// <summary>
	/// Verifies that a missing or blank key is refused.
	/// </summary>
	/// <param name="key">The key.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void FromVariantKey_NoKey_ShouldFail(string? key)
	{
		CatalogueVariantId.FromVariantKey(key).Error.Should().Be(VehicleCatalogueErrors.VariantIdInvalid);
	}
	#endregion

	#region Creation Tests
	/// <summary>
	/// Verifies that a derived id is read back equal.
	/// </summary>
	[Fact]
	public void Create_DerivedId_ShouldRoundTrip()
	{
		var id = CatalogueVariantId.FromVariantKey(Key).Value;

		CatalogueVariantId.Create(id.Value).Value.Should().Be(id);
	}

	/// <summary>
	/// Verifies that a text of the wrong shape is refused.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("v1-0123456789abcde")]
	[InlineData("v1-0123456789abcdef0")]
	[InlineData("v2-0123456789abcdef")]
	[InlineData("V1-0123456789abcdef")]
	[InlineData("v1-0123456789ABCDEF")]
	[InlineData("v1-0123456789abcdeg")]
	public void Create_BadShape_ShouldFail(string? text)
	{
		CatalogueVariantId.Create(text).Error.Should().Be(VehicleCatalogueErrors.VariantIdInvalid);
	}
	#endregion
}
