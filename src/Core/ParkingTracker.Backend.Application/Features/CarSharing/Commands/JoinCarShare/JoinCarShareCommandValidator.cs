using FluentValidation;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Commands.JoinCarShare;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Refuses a join without a code or with a text far longer than one.
/// </summary>
public sealed class JoinCarShareCommandValidator : AbstractValidator<JoinCarShareCommand>
{
	#region Constants
	/// <summary>
	/// The longest text taken as a code, with room for spaces.
	/// </summary>
	public const int MaximumCodeLength = 32;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="JoinCarShareCommandValidator"/> class.
	/// </summary>
	public JoinCarShareCommandValidator()
	{
		_ = RuleFor(command => command.Code).NotEmpty().MaximumLength(MaximumCodeLength);
	}
	#endregion
}
