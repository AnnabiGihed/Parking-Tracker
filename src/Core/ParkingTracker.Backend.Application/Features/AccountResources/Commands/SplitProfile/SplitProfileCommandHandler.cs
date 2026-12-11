using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SplitProfile;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SplitProfileCommand"/> (ADR-0043): splits the profile of the account with <see cref="ProfileSplitter"/>,
///              the same split that the first access to the card or the places runs.
/// </summary>
public sealed class SplitProfileCommandHandler : ICommandHandler<SplitProfileCommand, bool>
{
	#region Fields
	/// <summary>
	/// Splits the profile.
	/// </summary>
	private readonly ProfileSplitter splitter;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SplitProfileCommandHandler"/> class.
	/// </summary>
	/// <param name="splitter">Splits the profile.</param>
	/// <exception cref="ArgumentNullException"><paramref name="splitter"/> is <see langword="null"/>.</exception>
	public SplitProfileCommandHandler(ProfileSplitter splitter)
	{
		ArgumentNullException.ThrowIfNull(splitter);
		this.splitter = splitter;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public Task<Result<bool>> Handle(SplitProfileCommand request, CancellationToken cancellationToken)
	{
		return splitter.SplitAsync(new UserAccountId(request.AccountId), cancellationToken);
	}
	#endregion
}
