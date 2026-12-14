using Microsoft.Extensions.Logging;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ReduceProfile;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ReduceProfileCommand"/> (ADR-0043): decrypts the kept profile of a profile that was split more than 30
///              days ago, drops the home, the work place, the favourites and the card (they live in the account resources now), and
///              encrypts the rest again under the same revision. The vehicle is the part that has no resource yet, so it is kept; a profile
///              without a vehicle ends with an empty payload. The moment the vehicle was cleared is kept with it. A payload that is damaged for good is left as it is and marked reduced,
///              so the pass stops trying it; a key that is unknown is a failure and nothing changes, so nothing is lost to a key that was
///              missing for a day.
/// </summary>
public sealed class ReduceProfileCommandHandler : ICommandHandler<ReduceProfileCommand, bool>
{
	#region Fields
	/// <summary>
	/// The encrypted profiles.
	/// </summary>
	private readonly IAccountProfileRepository profiles;

	/// <summary>
	/// Decrypts and encrypts the profile document.
	/// </summary>
	private readonly IProfileCipher cipher;

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReduceProfileCommandHandler"/> class.
	/// </summary>
	/// <param name="profiles">The encrypted profiles.</param>
	/// <param name="cipher">Decrypts and encrypts the profile document.</param>
	/// <param name="unitOfWork">The unit of work.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ReduceProfileCommandHandler(IAccountProfileRepository profiles, IProfileCipher cipher, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(profiles);
		ArgumentNullException.ThrowIfNull(cipher);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.profiles = profiles;
		this.cipher = cipher;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	/// <returns>
	/// <see langword="true"/> when the payload was reduced now, <see langword="false"/> when the profile is not due; a failure carries
	/// <c>Profile.KeyUnknown</c> when the key is not configured, or the failed save; a payload that is damaged for good is a success.
	/// </returns>
	public async Task<Result<bool>> Handle(ReduceProfileCommand request, CancellationToken cancellationToken)
	{
		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		var profile = await profiles.FindByIdAsync(new UserAccountId(request.AccountId), cancellationToken).ConfigureAwait(false);
		if (profile is null || !profile.NeedsReduction(today.AddDays(-CleanUpAccountResourcesCommandHandler.RetentionDays)))
		{
			return false;
		}

		var kept = profile.HasPayload ? Reduce(profile) : Result.Success(new Reduction(null));
		if (kept.IsFailure && kept.Error != ProfileErrors.Unreadable)
		{
			// A key that is unknown can be back with the next deploy: nothing changes and the next pass tries again.
			return Result.Failure<bool>(kept.Error, kept.ResultExceptionType);
		}

		if (kept.IsFailure)
		{
			// A payload that is damaged for good stays as it is and is marked reduced, so the maintenance stops retrying it.
			profile.KeepPayloadAsIs(today);
		}
		else
		{
			profile.ReducePayload(kept.Value.Document, today);
		}

		await profiles.UpdateAsync(profile, cancellationToken).ConfigureAwait(false);
		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		if (save.IsFailure)
		{
			return Result.Failure<bool>(save.Error, save.ResultExceptionType);
		}

		return true;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Decrypts the document, keeps the vehicle only and encrypts it under the same revision.
	/// </summary>
	/// <param name="profile">The stored profile.</param>
	/// <returns>The reduction, or the failure to read the payload.</returns>
	private Result<Reduction> Reduce(AccountProfile profile)
	{
		var stored = EncryptedProfile.Create(profile.KeyId, profile.Payload);
		if (stored.IsFailure)
		{
			// A key id or a payload that cannot even be read as an encrypted profile is damaged for good, like a tag that does not match.
			return Result.Failure<Reduction>(ProfileErrors.Unreadable);
		}

		var plain = cipher.Decrypt(profile.Id, profile.Revision, profile.SchemaVersion, stored.Value);
		if (plain.IsFailure)
		{
			return Result.Failure<Reduction>(plain.Error);
		}

		var document = ProfileDocumentJson.TryDeserialize(plain.Value);
		if (document is null)
		{
			return Result.Failure<Reduction>(ProfileErrors.Unreadable);
		}

		if (document.Vehicle is null && document.Cleared?.Vehicle is null)
		{
			return Result.Success(new Reduction(null));
		}

		var cleared = document.Cleared?.Vehicle is { } vehicleClearedAt ? new ProfileClearedSections(null, null, vehicleClearedAt, null) : null;
		var vehicleOnly = document with { Home = null, Work = null, Favourites = document.Favourites with { Places = [] }, Card = null, Cleared = cleared };
		return Result.Success(new Reduction(cipher.Encrypt(profile.Id, profile.Revision, profile.SchemaVersion, ProfileDocumentJson.Serialize(vehicleOnly))));
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : What is kept of a profile payload: the re-encrypted vehicle document, or nothing when there was no vehicle (a
	///              <see cref="Result"/> cannot carry <see langword="null"/>).
	/// </summary>
	/// <param name="Document">The re-encrypted document; <see langword="null"/> when nothing is kept.</param>
	private sealed record Reduction(EncryptedProfile? Document);
	#endregion
}
