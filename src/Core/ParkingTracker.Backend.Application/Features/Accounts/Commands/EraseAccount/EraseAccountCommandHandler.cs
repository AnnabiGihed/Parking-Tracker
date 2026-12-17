using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Accounts.Commands.EraseAccount;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Handles <see cref="EraseAccountCommand"/> (ADR-0015, architecture 6.1): deletes the account with its sessions, its encrypted profile and its preferences
///              (and its card, places, vehicle and parking session; the foreign key would cascade, but the deletion is staged explicitly so the intent does not hide in the schema) and
///              records its subject hash in the erasure log, staged together and saved by one unit of work, so either both happen or
///              neither does. It is idempotent: an account that is gone is a success, also when a second request erased it first. The erasure log is not a ban; the same Google
///              account can sign in again and gets a new account.
/// </summary>
public sealed class EraseAccountCommandHandler : ICommandHandler<EraseAccountCommand>
{
	#region Fields
	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts;

	/// <summary>
	/// The encrypted profiles.
	/// </summary>
	private readonly IAccountProfileRepository profiles;

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IAccountPreferencesRepository preferences;

	/// <summary>
	/// The encrypted card.
	/// </summary>
	private readonly IAccountResourceRepository<AccountCard> cards;

	/// <summary>
	/// The encrypted places.
	/// </summary>
	private readonly IAccountResourceRepository<AccountPlaces> places;

	/// <summary>
	/// The encrypted vehicle.
	/// </summary>
	private readonly IAccountResourceRepository<AccountVehicle> vehicles;

	/// <summary>
	/// The encrypted parking session.
	/// </summary>
	private readonly IAccountResourceRepository<AccountParkingSession> parkingSessions;

	/// <summary>
	/// The erasure log.
	/// </summary>
	private readonly IErasureLog erasureLog;

	/// <summary>
	/// Saves the deletion and the record in one transaction.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="EraseAccountCommandHandler"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="profiles">The encrypted profiles.</param>
	/// <param name="preferences">The preferences.</param>
	/// <param name="cards">The encrypted card.</param>
	/// <param name="places">The encrypted places.</param>
	/// <param name="vehicles">The encrypted vehicle.</param>
	/// <param name="parkingSessions">The encrypted parking session.</param>
	/// <param name="erasureLog">The erasure log.</param>
	/// <param name="unitOfWork">Saves the deletion and the record in one transaction.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public EraseAccountCommandHandler(IUserAccountRepository accounts, IAccountProfileRepository profiles, IAccountPreferencesRepository preferences, IAccountResourceRepository<AccountCard> cards, IAccountResourceRepository<AccountPlaces> places, IAccountResourceRepository<AccountVehicle> vehicles, IAccountResourceRepository<AccountParkingSession> parkingSessions, IErasureLog erasureLog, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(profiles);
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(cards);
		ArgumentNullException.ThrowIfNull(places);
		ArgumentNullException.ThrowIfNull(vehicles);
		ArgumentNullException.ThrowIfNull(parkingSessions);
		ArgumentNullException.ThrowIfNull(erasureLog);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.accounts = accounts;
		this.profiles = profiles;
		this.preferences = preferences;
		this.cards = cards;
		this.places = places;
		this.vehicles = vehicles;
		this.parkingSessions = parkingSessions;
		this.erasureLog = erasureLog;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(EraseAccountCommand request, CancellationToken cancellationToken)
	{
		var account = await accounts.FindByIdAsync(new UserAccountId(request.AccountId), cancellationToken).ConfigureAwait(false);
		if (account is null)
		{
			return Result.Success();
		}

		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		await erasureLog.RecordAsync(account.SubjectHash, today, cancellationToken).ConfigureAwait(false);
		var profile = await profiles.FindByIdAsync(account.Id, cancellationToken).ConfigureAwait(false);
		if (profile is not null)
		{
			await profiles.DeleteAsync(profile, cancellationToken).ConfigureAwait(false);
		}

		var stored = await preferences.FindByIdAsync(account.Id, cancellationToken).ConfigureAwait(false);
		if (stored is not null)
		{
			await preferences.DeleteAsync(stored, cancellationToken).ConfigureAwait(false);
		}

		await DeleteRowAsync(cards, account.Id, cancellationToken).ConfigureAwait(false);
		await DeleteRowAsync(places, account.Id, cancellationToken).ConfigureAwait(false);
		await DeleteRowAsync(vehicles, account.Id, cancellationToken).ConfigureAwait(false);
		await DeleteRowAsync(parkingSessions, account.Id, cancellationToken).ConfigureAwait(false);
		await accounts.DeleteAsync(account, cancellationToken).ConfigureAwait(false);
		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		return save.IsSuccess || await IsGoneAsync(request.AccountId, cancellationToken).ConfigureAwait(false) ? Result.Success() : save;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Stages the deletion of the row of an account resource, when there is one.
	/// </summary>
	/// <typeparam name="TResource">The resource.</typeparam>
	/// <param name="rows">The rows of the resource.</param>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the deletion is staged.</returns>
	private static async Task DeleteRowAsync<TResource>(IAccountResourceRepository<TResource> rows, UserAccountId accountId, CancellationToken cancellationToken)
		where TResource : EncryptedAccountResource
	{
		var row = await rows.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (row is not null)
		{
			await rows.DeleteAsync(row, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Tells whether the account no longer exists. Two requests that erase the same account at once both read it; the one that
	/// loses the save finds it gone, and its goal, no account, is reached.
	/// </summary>
	/// <param name="accountId">The identifier of the account.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns><see langword="true"/> when the database has no such account.</returns>
	private async Task<bool> IsGoneAsync(Guid accountId, CancellationToken cancellationToken)
	{
		return await accounts.FindByIdAsync(new UserAccountId(accountId), cancellationToken).ConfigureAwait(false) is null;
	}
	#endregion
}
