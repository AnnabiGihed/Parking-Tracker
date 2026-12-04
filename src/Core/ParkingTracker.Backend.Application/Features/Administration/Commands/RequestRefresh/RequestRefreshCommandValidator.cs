using FluentValidation;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.RequestRefresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="RequestRefreshCommand"/> without a request identifier or an area code, or with a job that is not
///              defined.
/// </summary>
public sealed class RequestRefreshCommandValidator : AbstractValidator<RequestRefreshCommand>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RequestRefreshCommandValidator"/> class.
	/// </summary>
	public RequestRefreshCommandValidator()
	{
		_ = RuleFor(command => command.RequestId).NotEmpty();
		_ = RuleFor(command => command.AreaCode).NotEmpty();
		_ = RuleFor(command => command.Job).IsInEnum();
	}
	#endregion
}
