using System.Globalization;
using ParkingTracker.ApiService.Resources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.Errors;

namespace ParkingTracker.Api.E2E.Tests.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps the texts of the refusal of a notice version in step with the limit of
///              <see cref="AccountPreferences.MaximumNoticeVersionLength"/>: the domain error and the text in each of the three languages
///              state the same number as the constant that the handler and the column use.
/// </summary>
public sealed class AvailabilityNoticeTextsTests
{
	#region Tests
	/// <summary>
	/// Verifies that the domain error states the limit.
	/// </summary>
	[Fact]
	public void AvailabilityNoticeInvalid_ShouldStateTheMaximumLength()
	{
		AccountErrors.AvailabilityNoticeInvalid.Message.Should().Contain(AccountPreferences.MaximumNoticeVersionLength.ToString(CultureInfo.InvariantCulture));
	}

	/// <summary>
	/// Verifies that the text of each language states the limit.
	/// </summary>
	/// <param name="culture">The language; empty for the neutral English text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("fr")]
	[InlineData("nl")]
	public void ErrorText_ShouldStateTheMaximumLength(string culture)
	{
		var text = ErrorTexts.ResourceManager.GetString(AccountErrors.AvailabilityNoticeInvalid.Code, CultureInfo.GetCultureInfo(culture));

		text.Should().Contain(AccountPreferences.MaximumNoticeVersionLength.ToString(CultureInfo.InvariantCulture));
	}
	#endregion
}
