using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Accounts.Commands.SavePreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SavePreferencesCommand"/> (ADR-0044): reads the language with <see cref="AppLanguage.Parse"/> and
///              stores it, creating the preferences of the account or replacing the stored language; the last write wins. The
///              language is checked here and not in a FluentValidation validator because the validation pipeline names its failures
///              after the property, and the answer must carry the code of <c>AccountErrors.LanguageUnsupported</c>. An unknown
///              account is an authentication failure. Two first writes that race both create the row; the loser fails the save with a
///              conflict, and the caller writes again.
/// </summary>
public sealed class SavePreferencesCommandHandler : ICommandHandler<SavePreferencesCommand>
{
	#region Fields
	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts;

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IAccountPreferencesRepository preferences;

	/// <summary>
	/// Saves the staged preferences.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SavePreferencesCommandHandler"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="preferences">The preferences.</param>
	/// <param name="unitOfWork">Saves the staged preferences.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SavePreferencesCommandHandler(IUserAccountRepository accounts, IAccountPreferencesRepository preferences, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.accounts = accounts;
		this.preferences = preferences;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(SavePreferencesCommand request, CancellationToken cancellationToken)
	{
		if (request.AccountId == Guid.Empty)
		{
			return Result.Failure(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var language = AppLanguage.Parse(request.Language);
		if (language.IsFailure)
		{
			return Result.Failure(language.Error, ResultExceptionType.ValidationError);
		}

		var account = await accounts.FindByIdAsync(new UserAccountId(request.AccountId), cancellationToken).ConfigureAwait(false);
		if (account is null)
		{
			return Result.Failure(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		await StageAsync(account.Id, language.Value, today, cancellationToken).ConfigureAwait(false);
		return await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Stages the new language: a replacement of the stored preferences, or the first preferences of the account.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="language">The language to store.</param>
	/// <param name="today">The day of the write.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the change is staged.</returns>
	private async Task StageAsync(UserAccountId accountId, AppLanguage language, DateOnly today, CancellationToken cancellationToken)
	{
		var existing = await preferences.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (existing is null)
		{
			await preferences.AddAsync(AccountPreferences.Create(accountId, language, today), cancellationToken).ConfigureAwait(false);
			return;
		}

		existing.ChangeLanguage(language, today);
		await preferences.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
