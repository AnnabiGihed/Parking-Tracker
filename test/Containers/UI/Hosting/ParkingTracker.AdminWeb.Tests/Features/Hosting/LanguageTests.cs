using System.Net;
using System.Net.Http.Headers;
using System.Web;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.Contracts.Features.Accounts;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Host tests of the language of the admin app (ADR-0044, step 7): the shell is written in the language of the browser, the
///              language stored with the account at the API wins over the browser and travels in the cookie, a failed read of it does
///              not stop the sign-in, and the language form stores the choice at the API, rewrites the claim and refuses a language the
///              app does not offer, a missing antiforgery token and a return address outside the site.
/// </summary>
[Collection(AdminHostGroup.Name)]
public sealed class LanguageTests
{
	#region Test Infrastructure
	/// <summary>
	/// Reads the start page with a browser language.
	/// </summary>
	/// <param name="client">The client that keeps the cookies.</param>
	/// <param name="acceptLanguage">The <c>Accept-Language</c> header.</param>
	/// <returns>The HTML of the page.</returns>
	private static async Task<string> GetPageAsync(HttpClient client, string acceptLanguage)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/", UriKind.Relative));
		request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(acceptLanguage));
		using var response = await client.SendAsync(request).ConfigureAwait(false);
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Posts the language form with a valid antiforgery token.
	/// </summary>
	/// <param name="client">The signed-in client.</param>
	/// <param name="language">The language code.</param>
	/// <param name="returnUrl">The address to return to.</param>
	/// <returns>The answer.</returns>
	private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string language, string returnUrl)
	{
		var lines = (await client.GetStringAsync(new Uri(TestEndpointsFilter.AntiforgeryPath, UriKind.Relative)).ConfigureAwait(false)).Split('\n');
		return await client.PostAsync(new Uri("/language", UriKind.Relative), new FormUrlEncodedContent(
		[
			new KeyValuePair<string, string>(lines[0], lines[1]),
			new KeyValuePair<string, string>("language", language),
			new KeyValuePair<string, string>("returnUrl", returnUrl),
		])).ConfigureAwait(false);
	}

	/// <summary>
	/// Signs in through the fake Google, so that the events of the sign-in run.
	/// </summary>
	/// <param name="factory">The host.</param>
	/// <param name="client">The client that keeps the cookies.</param>
	/// <returns>A task that completes when the callback is answered.</returns>
	private static async Task SignInThroughGoogleAsync(AdminWebFactory factory, HttpClient client)
	{
		using var start = await client.GetAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);
		var query = HttpUtility.ParseQueryString(start.Headers.Location!.Query);
		factory.Google.NextIdToken = factory.Google.IssueIdToken(AdminWebFactory.ClientId, AdminWebFactory.AdminSubject, true, query["nonce"]);
		using var callback = await client.GetAsync(new Uri($"/signin-oidc?code=the-code&state={Uri.EscapeDataString(query["state"]!)}", UriKind.Relative)).ConfigureAwait(false);
		callback.StatusCode.Should().Be(HttpStatusCode.Found);
	}
	#endregion

	#region Shell Tests
	/// <summary>
	/// Verifies that the shell of a signed-in visitor is written in the language the browser asks for.
	/// </summary>
	/// <param name="header">The <c>Accept-Language</c> header.</param>
	/// <param name="language">The expected language of the page.</param>
	/// <param name="title">The expected title of the page.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("fr-BE", "fr", "Administration Parking Tracker")]
	[InlineData("nl", "nl", "Parking Tracker-beheer")]
	[InlineData("de", "en", "Parking Tracker admin")]
	public async Task Shell_ShouldFollowTheAcceptLanguageHeader(string header, string language, string title)
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		var html = await GetPageAsync(client, header);

		html.Should().Contain($"<html lang=\"{language}\"").And.Contain($"<title>{title}</title>");
	}

	/// <summary>
	/// Verifies that the language stored with the account is read at sign-in, kept in the cookie and chosen before the browser's.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_AccountWithAStoredLanguage_ShouldUseItBeforeTheBrowserLanguage()
	{
		using var factory = new AdminWebFactory();
		factory.Preferences.GetAsync("access-1", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument("nl")));
		using var client = factory.CreateSiteClient();

		await SignInThroughGoogleAsync(factory, client);

		(await GetPageAsync(client, "fr")).Should().Contain("<html lang=\"nl\"");
	}

	/// <summary>
	/// Verifies that an account without a stored language, or a read that fails, still signs in and reads the browser's language.
	/// </summary>
	/// <param name="stored">Whether the read works and finds no language, or fails.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SignIn_NoStoredLanguage_ShouldUseTheBrowserLanguage(bool stored)
	{
		using var factory = new AdminWebFactory();
		if (!stored)
		{
			factory.Preferences.GetAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
				.Returns(AdminApiErrors.Failure<PreferencesDocument>(AdminApiErrors.Unavailable()));
		}

		using var client = factory.CreateSiteClient();
		await SignInThroughGoogleAsync(factory, client);

		(await GetPageAsync(client, "fr")).Should().Contain("<html lang=\"fr\"");
	}
	#endregion

	#region Language Form Tests
	/// <summary>
	/// Verifies that the form stores the language at the API, rewrites the cookie claim and returns to the page, which then loads in
	/// the new language whatever the browser asks for.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Post_Language_ShouldStoreItAtTheApiAndSwitchThePage()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		using var answer = await PostAsync(client, "fr", "/runs?page=2");

		answer.StatusCode.Should().Be(HttpStatusCode.Found);
		answer.Headers.Location!.OriginalString.Should().Be("/runs?page=2");
		await factory.Preferences.Received(1).SaveLanguageAsync("access-1", "fr", Arg.Any<string?>(), Arg.Any<CancellationToken>());
		(await GetPageAsync(client, "nl")).Should().Contain("<html lang=\"fr\"");
	}

	/// <summary>
	/// Verifies that a language the app does not offer is refused and nothing is stored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Post_UnsupportedLanguage_ShouldAnswer400AndStoreNothing()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		using var answer = await PostAsync(client, "de", "/");

		answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		await factory.Preferences.DidNotReceiveWithAnyArgs().SaveLanguageAsync(default!, default!, default, default);
	}

	/// <summary>
	/// Verifies that a post without the antiforgery token is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Post_WithoutTheAntiforgeryToken_ShouldAnswer400()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		using var answer = await client.PostAsync(new Uri("/language", UriKind.Relative), new FormUrlEncodedContent([new KeyValuePair<string, string>("language", "fr")]));

		answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	/// <summary>
	/// Verifies that the cookie keeps its language and the admin returns to the page when the API refuses to store the new one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Post_ApiRefusesTheLanguage_ShouldKeepTheCookieAsItWas()
	{
		using var factory = new AdminWebFactory();
		factory.Preferences.SaveLanguageAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
			.Returns(AdminApiErrors.Failure(AdminApiErrors.Unavailable()));
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		using var answer = await PostAsync(client, "fr", "/");

		answer.StatusCode.Should().Be(HttpStatusCode.Found);
		(await GetPageAsync(client, "nl")).Should().Contain("<html lang=\"nl\"");
	}

	/// <summary>
	/// Verifies that a return address outside the site is replaced by the start page.
	/// </summary>
	/// <param name="target">The address in the form.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("https://evil.example/")]
	[InlineData("//evil.example/")]
	[InlineData("/\\evil.example/")]
	[InlineData("/\t/evil.example")]
	[InlineData("/\r\n/evil.example")]
	[InlineData("/page\r\nX-Injected: 1")]
	[InlineData("/ /evil.example")]
	public async Task Post_ReturnAddressOutsideTheSite_ShouldGoToTheStartPage(string target)
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();
		_ = await factory.SignInAsync(client);

		using var answer = await PostAsync(client, "fr", target);

		answer.Headers.Location!.OriginalString.Should().Be("/");
	}
	#endregion
}
