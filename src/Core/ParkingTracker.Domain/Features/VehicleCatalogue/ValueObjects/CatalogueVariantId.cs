using System.Security.Cryptography;
using System.Text;
using ParkingTracker.Domain.Features.VehicleCatalogue.Errors;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The stable identifier of a catalogue variant: <c>v1-</c> and the first 16 hexadecimal characters of the SHA-256 of
///              the canonical variant key, which is trimmed and normalised to Unicode form C before it is hashed. It stays the same across refreshes while the source facts are, so a saved vehicle keeps
///              pointing at its variant. A change to the key rules needs a new prefix (<c>v2-</c>), like the <c>pt-rows-v1</c> tag.
/// </summary>
public sealed record CatalogueVariantId
{
	#region Constants
	/// <summary>
	/// The prefix that names the version of the key rules.
	/// </summary>
	public const string Prefix = "v1-";

	/// <summary>
	/// The number of hexadecimal characters after the prefix.
	/// </summary>
	public const int HexLength = 16;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CatalogueVariantId"/> class.
	/// </summary>
	/// <param name="value">The identifier text.</param>
	private CatalogueVariantId(string value)
	{
		Value = value;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the identifier as text, for example <c>v1-0123456789abcdef</c>.
	/// </summary>
	public string Value { get; }
	#endregion

	#region Factory Methods
	/// <summary>
	/// Derives the identifier of a variant from its canonical key.
	/// </summary>
	/// <param name="variantKey">The canonical variant key: the same facts always give the same string. The key is trimmed and
	/// normalised to Unicode form C before it is hashed, so a letter written precomposed or decomposed gives the same id.</param>
	/// <returns>The identifier, or a failure when the key is empty.</returns>
	public static Result<CatalogueVariantId> FromVariantKey(string? variantKey)
	{
		if (string.IsNullOrWhiteSpace(variantKey))
		{
			return Result.Failure<CatalogueVariantId>(VehicleCatalogueErrors.VariantIdInvalid);
		}

		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(variantKey.Trim().Normalize(NormalizationForm.FormC)));
		return new CatalogueVariantId(Prefix + Convert.ToHexStringLower(hash)[..HexLength]);
	}

	/// <summary>
	/// Reads an identifier that was stored or received.
	/// </summary>
	/// <param name="text">The identifier text.</param>
	/// <returns>The identifier, or a failure when the text does not have the shape <c>v1-</c> and 16 lower-case hexadecimal characters.</returns>
	public static Result<CatalogueVariantId> Create(string? text)
	{
		return text is not null
			&& text.Length == Prefix.Length + HexLength
			&& text.StartsWith(Prefix, StringComparison.Ordinal)
			&& IsLowercaseHex(text.AsSpan(Prefix.Length))
				? new CatalogueVariantId(text)
				: Result.Failure<CatalogueVariantId>(VehicleCatalogueErrors.VariantIdInvalid);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether every character is a lower-case hexadecimal digit.
	/// </summary>
	/// <param name="characters">The characters to test.</param>
	/// <returns><see langword="true"/> when all are in 0 to 9 or a to f.</returns>
	private static bool IsLowercaseHex(ReadOnlySpan<char> characters)
	{
		foreach (var character in characters)
		{
			if (character is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
			{
				return false;
			}
		}

		return true;
	}
	#endregion
}
