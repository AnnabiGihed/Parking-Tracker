using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Accounts.Commands.CreateSignInChallenge;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Handles <see cref="CreateSignInChallengeCommand"/>: asks the verifier for a challenge, which is stored for five minutes.
///              The expired ones are removed in the same call, so the table never grows past what five minutes of requests make.
/// </summary>
public sealed class CreateSignInChallengeCommandHandler : ICommandHandler<CreateSignInChallengeCommand, CreateSignInChallengeResponse>
{
	#region Fields
	/// <summary>
	/// Issues the challenges.
	/// </summary>
	private readonly IGoogleSignInVerifier google;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CreateSignInChallengeCommandHandler"/> class.
	/// </summary>
	/// <param name="google">Issues the challenges.</param>
	/// <exception cref="ArgumentNullException"><paramref name="google"/> is <see langword="null"/>.</exception>
	public CreateSignInChallengeCommandHandler(IGoogleSignInVerifier google)
	{
		ArgumentNullException.ThrowIfNull(google);
		this.google = google;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<CreateSignInChallengeResponse>> Handle(CreateSignInChallengeCommand request, CancellationToken cancellationToken)
	{
		var challenge = await google.CreateChallengeAsync(cancellationToken).ConfigureAwait(false);
		return challenge.IsFailure
			? Result.Failure<CreateSignInChallengeResponse>(challenge.Error, challenge.ResultExceptionType)
			: new CreateSignInChallengeResponse(challenge.Value.Nonce, challenge.Value.ExpiresAt);
	}
	#endregion
}
