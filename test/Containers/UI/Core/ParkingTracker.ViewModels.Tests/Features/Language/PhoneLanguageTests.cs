using NSubstitute;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Language;

namespace ParkingTracker.ViewModels.Tests.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PhoneLanguage"/>: the first language of the phone's list that the app offers wins, whatever its
///              region or separator, and a list without an offered language gives English.
/// </summary>
public sealed class PhoneLanguageTests
{
	#region Default Tests
	/// <summary>
	/// Verifies the language chosen for several lists of the phone.
	/// </summary>
	/// <param name="tags">The tags of the phone, joined with a comma.</param>
	/// <param name="expected">The code expected.</param>
	[Theory]
	[InlineData("nl-BE,en", "nl")]
	[InlineData("fr_BE,nl_BE", "fr")]
	[InlineData("de,fr-CH,nl", "fr")]
	[InlineData("de", "en")]
	[InlineData("", "en")]
	public void Default_ShouldTakeTheFirstOfferedLanguage(string tags, string expected)
	{
		var locales = Substitute.For<IPhoneLocales>();
		locales.PreferredTags().Returns(tags.Split(',', StringSplitOptions.RemoveEmptyEntries));

		PhoneLanguage.Default(locales).Code.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a missing list is rejected.
	/// </summary>
	[Fact]
	public void Default_NullLocales_ShouldThrowArgumentNullException()
	{
		var act = () => PhoneLanguage.Default(null!); // null on purpose: proves the guard clause rejects it

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
