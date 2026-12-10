using System.Security.Cryptography;
using ParkingTracker.Domain.Features.Accounts.Services;
using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The SHA-256 hash of the canonical rows of a dataset, as 64 lowercase hexadecimal characters. Two snapshots with the
///              same hash hold the same data, so a rerun only moves the verification moment instead of publishing again.
/// </summary>
public sealed record ContentHash
{
	#region Properties
	/// <summary>
	/// Gets the hash as 64 lowercase hexadecimal characters.
	/// </summary>
	public string Value { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ContentHash"/> class.
	/// </summary>
	/// <param name="value">The 64 lowercase hexadecimal characters.</param>
	private ContentHash(string value)
	{
		Value = value;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the hash from its hexadecimal text, as stored.
	/// </summary>
	/// <param name="text">The hash as 64 lowercase hexadecimal characters.</param>
	/// <returns>The hash, or a <see cref="CoverageAreaErrors.ContentHashInvalid"/> failure.</returns>
	public static Result<ContentHash> Create(string? text)
	{
		return HashText.IsLowercaseHex256(text) ? new ContentHash(text!) : Result.Failure<ContentHash>(CoverageAreaErrors.ContentHashInvalid);
	}

	/// <summary>
	/// Computes the hash of the canonical bytes of a dataset's rows.
	/// </summary>
	/// <param name="canonicalRows">The rows in their canonical, ordered serialisation.</param>
	/// <returns>The SHA-256 hash of the bytes.</returns>
	public static ContentHash Compute(ReadOnlySpan<byte> canonicalRows)
	{
		return new ContentHash(Convert.ToHexStringLower(SHA256.HashData(canonicalRows)));
	}
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override string ToString() => Value;
	#endregion
}
