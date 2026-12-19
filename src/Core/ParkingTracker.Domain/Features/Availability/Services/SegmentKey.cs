using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ParkingTracker.Domain.Features.Shared.Services.Text;

namespace ParkingTracker.Domain.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Makes the stable key of a street segment (ADR-0045 section 1): the first 8 bytes (16 hexadecimal characters) of the
///              SHA-256 hash of the municipality code, the normalised French street name and the block ordinal. 64 bits keep the key
///              short for the phone, and with a few tens of thousands of segments the chance of two equal keys is about 1 in 10^10;
///              <see cref="SegmentBuilder"/> still checks every key it makes against the keys already used, so a collision never
///              reaches the table. The street name is normalised (case, accents and punctuation) so that a change of spelling
///              upstream does not change the key.
/// </summary>
public static class SegmentKey
{
	#region Constants
	/// <summary>
	/// The number of bytes of the hash kept in the key.
	/// </summary>
	private const int KeptBytes = 8;

	/// <summary>
	/// The length of a key in characters.
	/// </summary>
	public const int Length = KeptBytes * 2;
	#endregion

	#region Public Methods
	/// <summary>
	/// Names the street of a surface: the normalised French name, or the normalised Dutch name when upstream gave no French one.
	/// </summary>
	/// <param name="frenchName">The French name of the street.</param>
	/// <param name="dutchName">The Dutch name of the street.</param>
	/// <returns>The normalised name, or an empty text when the surface has no street name.</returns>
	public static string StreetOf(string? frenchName, string? dutchName)
	{
		var french = NameNormalizer.Normalize(frenchName);
		return french.Length > 0 ? french : NameNormalizer.Normalize(dutchName);
	}

	/// <summary>
	/// Makes the key of a block.
	/// </summary>
	/// <param name="areaCode">The code of the municipality area.</param>
	/// <param name="street">The normalised street name, from <see cref="StreetOf"/>.</param>
	/// <param name="ordinal">The position of the block along the street, from 1.</param>
	/// <returns>The key, 16 lowercase hexadecimal characters.</returns>
	/// <exception cref="ArgumentException"><paramref name="areaCode"/> or <paramref name="street"/> is <see langword="null"/> or blank.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="ordinal"/> is below 1.</exception>
	public static string Create(string areaCode, string street, int ordinal)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(areaCode);
		ArgumentException.ThrowIfNullOrWhiteSpace(street);
		ArgumentOutOfRangeException.ThrowIfLessThan(ordinal, 1);
		var text = string.Create(CultureInfo.InvariantCulture, $"{areaCode}\n{street}\n{ordinal}");
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
		return Convert.ToHexStringLower(hash.AsSpan(0, KeptBytes));
	}
	#endregion
}
