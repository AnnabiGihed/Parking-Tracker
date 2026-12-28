using System.Security.Cryptography;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Makes and reads the codes that join a shared car (ADR-0058): eight characters without look-alikes, shown as
///              <c>XXXX-XXXX</c>, of which only the hash is kept.
/// </summary>
internal static class ShareCode
{
	#region Constants
	/// <summary>
	/// The 32 characters of a code: no I, O, 0 or 1.
	/// </summary>
	internal const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // not-user-text: the characters of a code

	/// <summary>
	/// The number of characters of a code, without the separator.
	/// </summary>
	private const int Length = 8;

	/// <summary>
	/// The number of characters before the separator.
	/// </summary>
	private const int GroupLength = 4;

	/// <summary>
	/// The separator, for reading ease only.
	/// </summary>
	private const string Separator = "-";
	#endregion

	#region Internal Methods
	/// <summary>
	/// Makes a code.
	/// </summary>
	/// <returns>The code as it is shown.</returns>
	internal static string New()
	{
		var code = RandomNumberGenerator.GetString(Alphabet, Length);
		return string.Concat(code.AsSpan(0, GroupLength), Separator, code.AsSpan(GroupLength));
	}

	/// <summary>
	/// Hashes a code as it was typed: separators, spaces and case do not count.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <returns>The hash.</returns>
	internal static ShareCodeHash Hash(string code)
	{
		var normalized = code.Replace(Separator, string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
		return ShareCodeHash.Create(RandomToken.Hash(normalized)).Value;
	}
	#endregion
}
