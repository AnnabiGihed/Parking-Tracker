using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AccountPreferences"/> (ADR-0044): creating the preferences of an account with its language
///              and day, replacing the language, refusing missing arguments, and the language code that the API reads being refused
///              when it is not offered.
/// </summary>
public sealed class AccountPreferencesTests
{
	#region Static Instances
	/// <summary>
	/// The day of the first write in the tests.
	/// </summary>
	private static readonly DateOnly Today = new(2026, 12, 10);
	#endregion

	#region Create Tests
	/// <summary>
	/// Verifies that the preferences take the identifier of the account, the language and the day.
	/// </summary>
	[Fact]
	public void Create_ShouldKeepTheAccountTheLanguageAndTheDay()
	{
		var accountId = UserAccountId.New();

		var preferences = AccountPreferences.Create(accountId, AppLanguage.Dutch, Today);

		preferences.Id.Should().Be(accountId);
		preferences.Language.Should().Be(AppLanguage.Dutch);
		preferences.UpdatedOn.Should().Be(Today);
	}

	/// <summary>
	/// Verifies that a missing account or language is refused.
	/// </summary>
	[Fact]
	public void Create_WithMissingArguments_ShouldThrow()
	{
		var withoutAccount = () => AccountPreferences.Create(null!, AppLanguage.English, Today);
		var withoutLanguage = () => AccountPreferences.Create(UserAccountId.New(), null!, Today);

		withoutAccount.Should().Throw<ArgumentNullException>();
		withoutLanguage.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Change Language Tests
	/// <summary>
	/// Verifies that changing the language replaces it and moves the day.
	/// </summary>
	[Fact]
	public void ChangeLanguage_ShouldReplaceTheLanguageAndTheDay()
	{
		var preferences = AccountPreferences.Create(UserAccountId.New(), AppLanguage.English, Today);

		preferences.ChangeLanguage(AppLanguage.French, Today.AddDays(1));

		preferences.Language.Should().Be(AppLanguage.French);
		preferences.UpdatedOn.Should().Be(Today.AddDays(1));
	}

	/// <summary>
	/// Verifies that a missing language is refused and the stored one stays.
	/// </summary>
	[Fact]
	public void ChangeLanguage_WithoutLanguage_ShouldThrowAndKeepTheLanguage()
	{
		var preferences = AccountPreferences.Create(UserAccountId.New(), AppLanguage.English, Today);

		var act = () => preferences.ChangeLanguage(null!, Today);

		act.Should().Throw<ArgumentNullException>();
		preferences.Language.Should().Be(AppLanguage.English);
	}

	/// <summary>
	/// Verifies that a language code that is not offered is refused before it can reach the aggregate.
	/// </summary>
	/// <param name="code">The code to read.</param>
	[Theory]
	[InlineData("de")]
	[InlineData("")]
	[InlineData(null)]
	public void Parse_UnsupportedCode_ShouldFailWithTheLanguageError(string? code)
	{
		AppLanguage.Parse(code).Error.Should().Be(AccountErrors.LanguageUnsupported);
	}
	#endregion
}
