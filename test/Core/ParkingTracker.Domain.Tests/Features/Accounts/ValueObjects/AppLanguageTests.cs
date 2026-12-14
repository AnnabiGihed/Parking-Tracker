using ParkingTracker.Domain.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.Accounts.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AppLanguage"/>: the three offered languages, the English default, parsing that ignores case
///              and spaces, and the refusal of every other value.
/// </summary>
public sealed class AppLanguageTests
{
	#region List Tests
	/// <summary>
	/// Verifies that the list holds English, French and Dutch, in that order.
	/// </summary>
	[Fact]
	public void All_ShouldListEnglishFrenchAndDutch()
	{
		AppLanguage.All.Select(language => language.Code).Should().Equal("en", "fr", "nl");
	}

	/// <summary>
	/// Verifies that English is the default.
	/// </summary>
	[Fact]
	public void Default_ShouldBeEnglish()
	{
		AppLanguage.Default.Should().Be(AppLanguage.English);
	}
	#endregion

	#region Parse Tests
	/// <summary>
	/// Verifies that an offered code is read, whatever its case and surrounding spaces.
	/// </summary>
	/// <param name="code">The code to read.</param>
	/// <param name="expected">The code of the language expected.</param>
	[Theory]
	[InlineData("en", "en")]
	[InlineData("fr", "fr")]
	[InlineData("nl", "nl")]
	[InlineData("NL", "nl")]
	[InlineData(" Fr ", "fr")]
	public void Parse_OfferedCode_ShouldSucceed(string code, string expected)
	{
		var result = AppLanguage.Parse(code);

		result.IsSuccess.Should().BeTrue();
		result.Value.Code.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a missing, empty, regional or unknown code is refused with the language error.
	/// </summary>
	/// <param name="code">The code to refuse.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("de")]
	[InlineData("fr-BE")]
	[InlineData("english")]
	public void Parse_OtherValue_ShouldFail(string? code)
	{
		var result = AppLanguage.Parse(code);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(AccountErrors.LanguageUnsupported);
	}

	/// <summary>
	/// Verifies that two languages read from the same code are equal.
	/// </summary>
	[Fact]
	public void Parse_SameCode_ShouldBeEqualToTheListedLanguage()
	{
		AppLanguage.Parse("fr").Value.Should().Be(AppLanguage.French);
	}
	#endregion
}
