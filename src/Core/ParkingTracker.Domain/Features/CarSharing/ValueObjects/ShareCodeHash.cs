using ParkingTracker.Domain.Features.Accounts.Services;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CarSharing.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The SHA-256 of a code that joins a shared car, the only form in which the server keeps it (ADR-0058). It is written as
///              64 lowercase hexadecimal characters.
/// </summary>
public sealed record ShareCodeHash
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ShareCodeHash"/> class.
	/// </summary>
	/// <param name="value">The 64 lowercase hexadecimal characters.</param>
	private ShareCodeHash(string value)
	{
		Value = value;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the hash as 64 lowercase hexadecimal characters.
	/// </summary>
	public string Value { get; }
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the hash from its hexadecimal text.
	/// </summary>
	/// <param name="text">The hash as 64 lowercase hexadecimal characters.</param>
	/// <returns>The hash, or <see cref="CarShareErrors.CodeHashInvalid"/> when the text does not have that shape.</returns>
	public static Result<ShareCodeHash> Create(string? text)
	{
		return HashText.IsLowercaseHex256(text)
			? new ShareCodeHash(text!)
			: Result.Failure<ShareCodeHash>(CarShareErrors.CodeHashInvalid);
	}
	#endregion
}
