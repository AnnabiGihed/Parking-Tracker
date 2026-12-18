using System.Globalization;
using Bunit;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Alerts;
using ParkingTracker.AdminWeb.Features.Freshness;
using ParkingTracker.AdminWeb.Features.Shared;
using ParkingTracker.AdminWeb.Features.Shell;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.ParkingData.Freshness;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.Pages;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests of the texts of the admin app in French and Dutch (ADR-0044, step 7): a page rendered in the language shows
///              its title, its notices, its status words and its ages in that language. The tests set the UI culture of the thread, which
///              the English pin of the assembly puts back after each test.
/// </summary>
public sealed class AdminTextsTranslationTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The context the components render in.
	/// </summary>
	private readonly PageTestContext context = new();
	#endregion

	#region Translation Tests
	/// <summary>
	/// Verifies that the alerts page shows its title and its empty notice in the language.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="title">The expected title.</param>
	/// <param name="empty">The expected notice of an empty list.</param>
	[Theory]
	[InlineData("fr", "Alertes", "Aucune alerte ouverte.")]
	[InlineData("nl", "Waarschuwingen", "Geen openstaande waarschuwingen.")]
	public void AlertsPage_NoAlerts_ShouldBeWrittenInTheLanguage(string language, string title, string empty)
	{
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
		context.Api.GetAlertsAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAlertsResponse([])));

		var page = context.Render<AlertsPage>();

		page.Find("h1").TextContent.Should().Be(title);
		page.Markup.Should().Contain(empty);
	}

	/// <summary>
	/// Verifies that the freshness board shows the status word and the age of a source in the language.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="status">The expected status word.</param>
	/// <param name="age">The expected age.</param>
	[Theory]
	[InlineData("fr", "À jour", "il y a 5 min")]
	[InlineData("nl", "Actueel", "5 min geleden")]
	public void Freshness_StatusAndAge_ShouldBeWrittenInTheLanguage(string language, string status, string age)
	{
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
		var verified = context.Clock.GetUtcNow().AddMinutes(-5);
		context.Api.GetAreasAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAreasResponse(
		[
			new AdminAreaResponse("BE-BRU", "Municipality", [], [new FreshnessEntryResponse("BE-BRU", "Parking", verified, "Fresh")]),
		])));

		var page = context.Render<FreshnessPage>();

		page.Find(".status-badge .status-label").TextContent.Trim().Should().Be(status);
		page.Find("[data-area='BE-BRU']").TextContent.Should().Contain(age);
		page.Find(".status-badge").GetAttribute("data-status").Should().Be("Fresh");
	}

	/// <summary>
	/// Verifies that the shell renders its navigation, its language menu and its notices in the language, as a circuit does when the
	/// culture of the request is French or Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="alerts">The expected link to the alerts.</param>
	/// <param name="signOut">The expected sign-out button.</param>
	[Theory]
	[InlineData("fr", "Alertes", "Se déconnecter")]
	[InlineData("nl", "Waarschuwingen", "Afmelden")]
	public void MainLayout_ShouldBeWrittenInTheLanguageAndMarkTheCurrentOne(string language, string alerts, string signOut)
	{
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
		context.Api.GetAlertsAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AdminAlertsResponse([])));

		var layout = context.Render<MainLayout>();

		layout.Find("nav a[href='alerts']").TextContent.Should().Be(alerts);
		layout.Markup.Should().Contain(signOut);
		layout.Find($"button[value='{language}']").GetAttribute("aria-current").Should().Be("true");
		layout.FindAll("button[aria-current]").Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that the status filter shows the status words in the language and keeps the codes the API filters on as values.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="label">The expected label of the failed status.</param>
	[Theory]
	[InlineData("fr", "Échec")]
	[InlineData("nl", "Mislukt")]
	public void StatusOption_ShouldLabelInTheLanguageAndKeepTheCode(string language, string label)
	{
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

		var option = StatusOption.For(["Failed"]).Single();

		option.Should().Be(new StatusOption("Failed", label));
	}

	/// <summary>
	/// Verifies that the failure of the API is written in the language.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="expected">The expected sentence.</param>
	[Theory]
	[InlineData("fr", "L'API ne répond pas ; réessayez plus tard.")]
	[InlineData("nl", "De API antwoordt niet; probeer het later opnieuw.")]
	public void ApiError_Unavailable_ShouldBeWrittenInTheLanguage(string language, string expected)
	{
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

		AdminApiErrors.Unavailable().Message.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the age of a moment never seen and a placeholder template are filled in the language.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="never">The expected word for a moment that never happened.</param>
	/// <param name="hours">The expected age of three hours.</param>
	[Theory]
	[InlineData("fr", "jamais", "il y a 3 h")]
	[InlineData("nl", "nooit", "3 u geleden")]
	public void AgeText_ShouldBeWrittenInTheLanguage(string language, string never, string hours)
	{
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
		var now = context.Clock.GetUtcNow();

		AgeText.Of(null, now).Should().Be(never);
		AgeText.Of(now.AddHours(-3), now).Should().Be(hours);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		context.Dispose();
	}
	#endregion
}
