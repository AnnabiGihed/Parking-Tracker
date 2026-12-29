using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CarSharing.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of a shared car (ADR-0058); each code is stable and dotted.
/// </summary>
public static class CarShareErrors
{
	#region Static Instances
	/// <summary>
	/// The hash of a code is not 64 lowercase hexadecimal characters.
	/// </summary>
	public static readonly Error CodeHashInvalid = new("CarShare.CodeHash.Invalid", "A code hash is 64 lowercase hexadecimal characters.");

	/// <summary>
	/// The number added to the revisions a member sees is not a positive multiple of 2^31.
	/// </summary>
	public static readonly Error RevisionBaseInvalid = new("CarShare.RevisionBase.Invalid", "The revision base is a positive multiple of 2147483648.");

	/// <summary>
	/// The code is unknown, was used already or has expired; the three are not told apart.
	/// </summary>
	public static readonly Error CodeInvalid = new("CarShare.CodeInvalid", "The code is not valid. Ask for a new one.");

	/// <summary>
	/// The account entered its own code.
	/// </summary>
	public static readonly Error OwnCode = new("CarShare.OwnCode", "This is your own code. Enter it on the other phone.");

	/// <summary>
	/// The car already has a second person.
	/// </summary>
	public static readonly Error AlreadyShared = new("CarShare.AlreadyShared", "The car is already shared. Stop sharing first.");

	/// <summary>
	/// The account is the second person of a car and asked for a code.
	/// </summary>
	public static readonly Error MemberCannotShare = new("CarShare.MemberCannotShare", "You use another person's car, so you cannot share one. Stop sharing first.");

	/// <summary>
	/// The account is the second person of a car and entered another code.
	/// </summary>
	public static readonly Error AlreadyMember = new("CarShare.AlreadyMember", "You already use another person's car. Stop sharing first.");

	/// <summary>
	/// The account shares its car with a second person and entered a code.
	/// </summary>
	public static readonly Error OwnerCannotJoin = new("CarShare.OwnerCannotJoin", "You share your own car. Stop sharing first.");

	/// <summary>
	/// The account entered a valid code while its own car is saved.
	/// </summary>
	public static readonly Error CarStillSaved = new("CarShare.CarStillSaved", "Your own car is still saved. Delete it, then enter the code again.");

	/// <summary>
	/// The shared car is switched off.
	/// </summary>
	public static readonly Error SwitchedOff = new("CarShare.SwitchedOff", "Sharing a car is not available.");

	/// <summary>
	/// Only the second person of a car asks for its answer.
	/// </summary>
	public static readonly Error NotMember = new("CarShare.NotMember", "You do not use another person's car.");

	/// <summary>
	/// The answer for the shared car cannot be worked out now, for example because a data source is missing.
	/// </summary>
	public static readonly Error AnswerUnavailable = new("CarShare.AnswerUnavailable", "The answer for this car cannot be worked out now. Try again later.");
	#endregion
}
