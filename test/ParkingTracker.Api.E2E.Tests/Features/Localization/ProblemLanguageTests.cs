using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the language of the problem answers (ADR-0044, section 5) on the real API composition and a real
///              PostGIS server: <c>Accept-Language</c> deciding the title, the detail and the validation messages; the language stored
///              with the account deciding when the header is absent or not offered; English when neither says anything, word for word
///              as before; the header beating the stored language; <c>Content-Language</c> and <c>Vary</c>; and the problem type
///              staying the same in every language.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ProblemLanguageTests
{
	#region Constants
	/// <summary>
	/// The route of the profile endpoint.
	/// </summary>
	private const string ProfileRoute = "/api/v1/me/profile";

	/// <summary>
	/// The route of the preferences endpoint.
	/// </summary>
	private const string PreferencesRoute = "/api/v1/me/preferences";

	/// <summary>
	/// The Google subject the tests sign in with.
	/// </summary>
	private const string Subject = "google-subject-language";
	#endregion

	#region Static Instances
	/// <summary>
	/// The moment of the sections of the tests, a little in the past so the server accepts it at any clock.
	/// </summary>
	private static readonly DateTimeOffset Moment = DateTimeOffset.UtcNow.AddHours(-1);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ProblemLanguageTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ProblemLanguageTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Accept-Language Tests
	/// <summary>
	/// Verifies that a refused profile write with <c>Accept-Language: nl</c> has a Dutch title and a Dutch validation message, an
	/// unchanged type, and the language headers.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Put_InvalidProfile_WithAcceptLanguageDutch_ShouldAnswerInDutch()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await PutInvalidProfileAsync(harness, device.AccessToken, "nl");

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		response.Content.Headers.ContentLanguage.Should().Equal("nl");
		response.Headers.Vary.Should().Contain("Accept-Language");
		using var problem = await ReadProblemAsync(response);
		problem.RootElement.GetProperty("title").GetString().Should().Be("Validatiefout");
		problem.RootElement.GetProperty("type").GetString().Should().Be("ValidationError");
		problem.RootElement.GetProperty("detail").GetString().Should().Be("Er is een validatieprobleem opgetreden.");
		ValidationMessages(problem).Should().Contain("De breedtegraad ligt buiten het Brusselse Gewest.");
	}

	/// <summary>
	/// Verifies that the same refusal in French is French, and that a rule without a message of its own uses the French message of
	/// FluentValidation.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Put_InvalidProfile_WithAcceptLanguageFrench_ShouldAnswerInFrench()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await PutInvalidProfileAsync(harness, device.AccessToken, "fr-BE,fr;q=0.9");

		using var problem = await ReadProblemAsync(response);
		problem.RootElement.GetProperty("title").GetString().Should().Be("Erreur de validation");
		ValidationMessages(problem).Should().Contain("La latitude est en dehors de la Région bruxelloise.");
		ValidationMessages(problem).Should().Contain(message => message.Contains("pas être vide", StringComparison.Ordinal) || message.Contains("doit pas", StringComparison.Ordinal), "the built-in French message of the make rule");
	}

	/// <summary>
	/// Verifies that without a header and without a stored language the answer is English, word for word as it was before.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Put_InvalidProfile_WithoutHeaderOrStoredLanguage_ShouldAnswerInEnglishAsBefore()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await PutInvalidProfileAsync(harness, device.AccessToken, null);

		response.Content.Headers.ContentLanguage.Should().Equal("en");
		using var problem = await ReadProblemAsync(response);
		problem.RootElement.GetProperty("title").GetString().Should().Be("Validation Error");
		problem.RootElement.GetProperty("detail").GetString().Should().Be("A validation problem occurred.");
		ValidationMessages(problem).Should().Contain("The latitude is outside the Brussels region.");
	}
	#endregion

	#region Stored Language Tests
	/// <summary>
	/// Verifies that after the account stored French, an answer without a header is French.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NotFound_WithoutHeader_AfterStoringFrench_ShouldAnswerInFrench()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);
		await StoreLanguageAsync(harness, device.AccessToken, "fr");

		var response = await GetProfileAsync(harness, device.AccessToken, null);

		response.StatusCode.Should().Be(HttpStatusCode.NotFound);
		response.Content.Headers.ContentLanguage.Should().Equal("fr");
		using var problem = await ReadProblemAsync(response);
		problem.RootElement.GetProperty("title").GetString().Should().Be("Introuvable");
		problem.RootElement.GetProperty("type").GetString().Should().Be("Profile.NotFound");
		problem.RootElement.GetProperty("detail").GetString().Should().Be("Le compte n'a pas encore de profil.");
	}

	/// <summary>
	/// Verifies that the header beats the stored language, and that a header with no offered language falls back to the stored one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NotFound_WithHeader_ShouldBeatTheStoredLanguageAndAnUnofferedHeaderShouldNot()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);
		await StoreLanguageAsync(harness, device.AccessToken, "fr");

		var withHeader = await GetProfileAsync(harness, device.AccessToken, "nl");
		var unoffered = await GetProfileAsync(harness, device.AccessToken, "de");

		(await TitleOfAsync(withHeader)).Should().Be("Niet gevonden");
		(await TitleOfAsync(unoffered)).Should().Be("Introuvable", "German is not offered, so the stored language decides");
	}

	/// <summary>
	/// Verifies that the answer to a refused preferences write is in the stored language and carries the language code as its type.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Put_UnsupportedLanguage_InDutch_ShouldAnswerInDutchWithTheSameType()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);
		using var request = new HttpRequestMessage(HttpMethod.Put, PreferencesRoute) { Content = JsonContent.Create(new PreferencesDocument("de")) };
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", device.AccessToken);
		request.Headers.AcceptLanguage.ParseAdd("nl");

		var response = await harness.Client.SendAsync(request);

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		using var problem = await ReadProblemAsync(response);
		problem.RootElement.GetProperty("type").GetString().Should().Be("Account.Language.Unsupported");
		problem.RootElement.GetProperty("title").GetString().Should().Be("Ongeldig verzoek");
		problem.RootElement.GetProperty("detail").GetString().Should().Be("De taal is een van en, fr en nl.");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a profile document whose home lies outside Brussels and whose vehicle has no make.
	/// </summary>
	/// <returns>The document.</returns>
	private static ProfileDocument InvalidDocument()
	{
		return new ProfileDocument(
			ProfileDocument.SupportedSchemaVersion,
			new ProfilePlaceSection("Home", 48.0, 4.3525, null, Moment),
			null,
			new ProfileFavouritesSection(Moment, []),
			new ProfileVehicleSection(string.Empty, "Zoe", 2021, "Electric", "Unknown", ["Type2"], 52.0, 300, null, Moment),
			null);
	}

	/// <summary>
	/// Sends the invalid document as a first write.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <param name="acceptLanguage">The value of <c>Accept-Language</c>; <see langword="null"/> for no header.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> PutInvalidProfileAsync(SignInHarness harness, string accessToken, string? acceptLanguage)
	{
		var request = new HttpRequestMessage(HttpMethod.Put, ProfileRoute) { Content = JsonContent.Create(InvalidDocument()) };
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
		if (acceptLanguage is not null)
		{
			request.Headers.AcceptLanguage.ParseAdd(acceptLanguage);
		}

		return harness.Client.SendAsync(request);
	}

	/// <summary>
	/// Reads the profile of the account.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <param name="acceptLanguage">The value of <c>Accept-Language</c>; <see langword="null"/> for no header.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> GetProfileAsync(SignInHarness harness, string accessToken, string? acceptLanguage)
	{
		var request = new HttpRequestMessage(HttpMethod.Get, ProfileRoute);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		if (acceptLanguage is not null)
		{
			request.Headers.AcceptLanguage.ParseAdd(acceptLanguage);
		}

		return harness.Client.SendAsync(request);
	}

	/// <summary>
	/// Stores the language of the account.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <param name="language">The language code.</param>
	/// <returns>A task that completes when the language is stored.</returns>
	private static async Task StoreLanguageAsync(SignInHarness harness, string accessToken, string language)
	{
		using var request = new HttpRequestMessage(HttpMethod.Put, PreferencesRoute) { Content = JsonContent.Create(new PreferencesDocument(language)) };
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		using var response = await harness.Client.SendAsync(request).ConfigureAwait(false);
		_ = response.EnsureSuccessStatusCode();
	}

	/// <summary>
	/// Reads the body of a problem answer.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <returns>The parsed body.</returns>
	private static async Task<JsonDocument> ReadProblemAsync(HttpResponseMessage response)
	{
		return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
	}

	/// <summary>
	/// Reads the title of a problem answer.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <returns>The title.</returns>
	private static async Task<string?> TitleOfAsync(HttpResponseMessage response)
	{
		using var problem = await ReadProblemAsync(response).ConfigureAwait(false);
		return problem.RootElement.GetProperty("title").GetString();
	}

	/// <summary>
	/// Lists the messages of the validation errors of a problem answer.
	/// </summary>
	/// <param name="problem">The parsed body.</param>
	/// <returns>The messages.</returns>
	private static List<string> ValidationMessages(JsonDocument problem)
	{
		return problem.RootElement.GetProperty("validationErrors").EnumerateArray().Select(error => error.GetProperty("message").GetString()!).ToList();
	}
	#endregion
}
