using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Primitives;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of one account that the server needs to know in the clear (ADR-0044): today the language the app and
///              the API answers use. It is kept apart from the encrypted profile because the server reads it on every request to
///              answer in that language. It shares the identifier of its account, so an account has at most one. Writes are
///              last-write-wins: there is one field and no revision. The aggregate holds no clock, and dispatches no domain event.
/// </summary>
public sealed class AccountPreferences : LightweightAggregateRoot<UserAccountId>
{
	#region Properties
	/// <summary>
	/// Gets the language the account chose.
	/// </summary>
	public AppLanguage Language { get; private set; } = default!;

	/// <summary>
	/// Gets the day of the last write, to the day.
	/// </summary>
	public DateOnly UpdatedOn { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountPreferences"/> class for the persistence layer.
	/// </summary>
	private AccountPreferences()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AccountPreferences"/> class.
	/// </summary>
	/// <param name="accountId">The account the preferences belong to.</param>
	/// <param name="language">The language the account chose.</param>
	/// <param name="today">The day of the write.</param>
	private AccountPreferences(UserAccountId accountId, AppLanguage language, DateOnly today)
		: base(accountId)
	{
		Language = language;
		UpdatedOn = today;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the preferences of an account that has none.
	/// </summary>
	/// <param name="accountId">The account the preferences belong to.</param>
	/// <param name="language">The language the account chose.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>The preferences.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> or <paramref name="language"/> is <see langword="null"/>.</exception>
	public static AccountPreferences Create(UserAccountId accountId, AppLanguage language, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		ArgumentNullException.ThrowIfNull(language);
		return new AccountPreferences(accountId, language, today);
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Replaces the language.
	/// </summary>
	/// <param name="language">The new language.</param>
	/// <param name="today">The day of the write.</param>
	/// <exception cref="ArgumentNullException"><paramref name="language"/> is <see langword="null"/>.</exception>
	public void ChangeLanguage(AppLanguage language, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(language);
		Language = language;
		UpdatedOn = today;
	}
	#endregion
}
