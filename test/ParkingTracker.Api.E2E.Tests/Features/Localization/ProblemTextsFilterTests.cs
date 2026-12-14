using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ParkingTracker.ApiService.Features.Localization;
using ParkingTracker.ApiService.Resources;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Domain.Features.Accounts.Errors;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Api.E2E.Tests.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="ProblemTextsFilter"/> over the real resource files, read through the localizers of the
///              framework (ADR-0044, section 5): the title by status in each language, the detail by error code, the generic text of a
///              code without an entry, a problem without a detail staying without one, the translated validation messages, the
///              type left alone, the language headers, and the English answer being the <c>Error.Message</c> of every error the
///              domain and the server application declare. The tests also prove that the localizers find the French and Dutch files.
///              They live here, like the tests of the profile cipher, because this is the only test project that references the API host.
/// </summary>
public sealed class ProblemTextsFilterTests
{
	#region Constants
	/// <summary>
	/// The codes whose text is deliberately not the message of the error: the code is shared by errors with different messages, so
	/// the entry is the general text.
	/// </summary>
	private static readonly string[] SharedCodes = ["Refresh.GuardRejected"];
	#endregion

	#region Title Tests
	/// <summary>
	/// Verifies that the title of a problem is the text of its status in the language of the request, English being today's title.
	/// </summary>
	/// <param name="culture">The language.</param>
	/// <param name="status">The status.</param>
	/// <param name="expected">The expected title.</param>
	[Theory]
	[InlineData("en", 404, "Not Found")]
	[InlineData("fr", 404, "Introuvable")]
	[InlineData("nl", 404, "Niet gevonden")]
	[InlineData("en", 401, "Unauthorized")]
	[InlineData("nl", 409, "Conflict")]
	[InlineData("fr", 412, "Condition préalable non remplie")]
	[InlineData("nl", 428, "Voorwaarde vereist")]
	[InlineData("en", 500, "Internal Server Error")]
	[InlineData("fr", 400, "Requête incorrecte")]
	public void Title_ByStatus_ShouldBeInTheLanguageOfTheRequest(string culture, int status, string expected)
	{
		var problem = new ProblemDetails { Status = status, Title = "Original", Type = "Some.Code", Detail = "Original" };

		Run(culture, problem);

		problem.Title.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a 400 with validation errors has the validation title, and a plain automatic model-binding answer its own.
	/// </summary>
	/// <param name="culture">The language.</param>
	/// <param name="validation">The expected title of a failed validation.</param>
	/// <param name="modelBinding">The expected title of the automatic answer.</param>
	[Theory]
	[InlineData("en", "Validation Error", "One or more validation errors occurred.")]
	[InlineData("fr", "Erreur de validation", "Une ou plusieurs erreurs de validation se sont produites.")]
	[InlineData("nl", "Validatiefout", "Er zijn een of meer validatiefouten opgetreden.")]
	public void Title_Of400_ShouldTellValidationFromModelBinding(string culture, string validation, string modelBinding)
	{
		var failed = new ProblemDetails { Status = 400, Type = ValidationErrors.ValidationError.Code };
		failed.Extensions["validationErrors"] = new List<Error> { new("Home.Latitude", "x") };
		var automatic = new ValidationProblemDetails { Status = 400, Title = "Original" };

		Run(culture, failed);
		Run(culture, automatic);

		failed.Title.Should().Be(validation);
		automatic.Title.Should().Be(modelBinding);
	}

	/// <summary>
	/// Verifies that the two problems that the parking data endpoints give their own title keep it, in the language of the request.
	/// </summary>
	/// <param name="culture">The language.</param>
	/// <param name="code">The problem type.</param>
	/// <param name="expected">The expected title.</param>
	[Theory]
	[InlineData("en", "parking-data-stale", "Parking data is out of date")]
	[InlineData("nl", "parking-data-stale", "De parkeergegevens zijn niet up-to-date")]
	[InlineData("en", "box-too-large", "Too many rows in the box")]
	[InlineData("fr", "box-too-large", "Trop de lignes dans le cadre")]
	public void Title_OfTheParkingDataProblems_ShouldBeTheirOwn(string culture, string code, string expected)
	{
		var problem = new ProblemDetails { Status = string.Equals(code, "box-too-large", StringComparison.Ordinal) ? 413 : 503, Type = code, Title = "Original", Detail = "Original" };

		Run(culture, problem);

		problem.Title.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a status without a title of its own keeps the title the problem has.
	/// </summary>
	[Fact]
	public void Title_OfAnUnknownStatus_ShouldStay()
	{
		var problem = new ProblemDetails { Status = 418, Title = "Kept" };

		Run("fr", problem);

		problem.Title.Should().Be("Kept");
	}
	#endregion

	#region Detail Tests
	/// <summary>
	/// Verifies that the detail is the text of the error code in each language, and that English is today's message.
	/// </summary>
	/// <param name="culture">The language.</param>
	/// <param name="expected">The expected detail.</param>
	[Theory]
	[InlineData("en", "The language is one of en, fr and nl.")]
	[InlineData("fr", "La langue est l'une de en, fr et nl.")]
	[InlineData("nl", "De taal is een van en, fr en nl.")]
	public void Detail_FromTheErrorCode_ShouldBeInTheLanguageOfTheRequest(string culture, string expected)
	{
		var problem = new ProblemDetails { Status = 400, Type = AccountErrors.LanguageUnsupported.Code, Detail = AccountErrors.LanguageUnsupported.Message };

		Run(culture, problem);

		problem.Detail.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a code without an entry gets the generic text of its status, and that the English message is never sent in
	/// another language.
	/// </summary>
	/// <param name="culture">The language.</param>
	/// <param name="expected">The expected detail.</param>
	[Theory]
	[InlineData("en", "The item was not found.")]
	[InlineData("fr", "L'élément est introuvable.")]
	[InlineData("nl", "Het item is niet gevonden.")]
	public void Detail_OfACodeWithoutAnEntry_ShouldBeTheGenericTextOfTheStatus(string culture, string expected)
	{
		var problem = new ProblemDetails { Status = 404, Type = "Unknown.Code", Detail = "An English message that must not be sent." };

		Run(culture, problem);

		problem.Detail.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the stale data answer keeps the identifiers of what is out of date and puts them in the sentence of the language.
	/// </summary>
	/// <param name="culture">The language.</param>
	/// <param name="expected">The expected detail.</param>
	[Theory]
	[InlineData("en", "Parking data is out of date: ixelles Zones Stale, uccle Zones Missing.")]
	[InlineData("fr", "Les données de stationnement ne sont pas à jour : ixelles Zones Stale, uccle Zones Missing.")]
	[InlineData("nl", "De parkeergegevens zijn niet up-to-date: ixelles Zones Stale, uccle Zones Missing.")]
	public void Detail_OfStaleData_ShouldKeepTheIdentifiersInTheSentenceOfTheLanguage(string culture, string expected)
	{
		var problem = new ProblemDetails { Status = 503, Type = "parking-data-stale", Detail = "Parking data is out of date: ixelles Zones Stale, uccle Zones Missing." };

		Run(culture, problem);

		problem.Detail.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a problem without a detail stays without one.
	/// </summary>
	[Fact]
	public void Detail_WhenAbsent_ShouldStayAbsent()
	{
		var problem = new ProblemDetails { Status = 500, Type = ProfileErrors.Unreadable.Code };

		Run("nl", problem);

		problem.Detail.Should().BeNull();
		problem.Title.Should().Be("Interne serverfout");
	}

	/// <summary>
	/// Verifies that the type of the problem, which clients and tests match on, is not changed.
	/// </summary>
	/// <param name="culture">The language.</param>
	[Theory]
	[InlineData("en")]
	[InlineData("fr")]
	[InlineData("nl")]
	public void Type_ShouldNeverChange(string culture)
	{
		var problem = new ProblemDetails { Status = 409, Type = "Persistence.Concurrency", Detail = "x" };

		Run(culture, problem);

		problem.Type.Should().Be("Persistence.Concurrency");
	}

	/// <summary>
	/// Verifies that for every error the domain and the server application declare, the English detail is the message of the error,
	/// so English answers are the ones that clients and tests already have. The code that several errors share is the exception.
	/// </summary>
	[Fact]
	public void Detail_InEnglish_ShouldBeTheMessageOfEveryDeclaredError()
	{
		var errors = DeclaredErrors();
		errors.Should().HaveCountGreaterThan(60);

		foreach (var error in errors.Where(error => !SharedCodes.Contains(error.Code)))
		{
			var problem = new ProblemDetails { Status = 400, Type = error.Code, Detail = error.Message };

			Run("en", problem);

			problem.Detail.Should().Be(error.Message, "the English text of {0} is today's message", error.Code);
		}
	}

	/// <summary>
	/// Verifies that every declared error has a French and a Dutch text that differs from the English one, which proves that the
	/// satellite files are found and filled.
	/// </summary>
	[Fact]
	public void Detail_InFrenchAndDutch_ShouldDifferFromEnglishForEveryDeclaredError()
	{
		foreach (var error in DeclaredErrors())
		{
			foreach (var culture in new[] { "fr", "nl" })
			{
				var problem = new ProblemDetails { Status = 400, Type = error.Code, Detail = error.Message };

				Run(culture, problem);

				problem.Detail.Should().NotBe(error.Message, "{0} has a {1} text", error.Code, culture);
			}
		}
	}
	#endregion

	#region Validation Error Tests
	/// <summary>
	/// Verifies that a validation error whose code has an entry gets its text in the language of the request, and one without an
	/// entry (a property name, whose message FluentValidation wrote in that language) keeps its message.
	/// </summary>
	[Fact]
	public void ValidationErrors_WithACodeEntry_ShouldBeTranslatedAndTheOthersKept()
	{
		var problem = new ProblemDetails { Status = 400, Type = ValidationErrors.ValidationError.Code, Detail = ValidationErrors.ValidationError.Message };
		problem.Extensions["validationErrors"] = new List<Error>
		{
			new(AccountErrors.LanguageUnsupported.Code, AccountErrors.LanguageUnsupported.Message),
			new("Home.Latitude", "Déjà écrit"),
		};

		Run("fr", problem);

		var errors = problem.Extensions["validationErrors"].Should().BeAssignableTo<IReadOnlyCollection<Error>>().Subject;
		errors.Select(error => error.Code).Should().Equal(AccountErrors.LanguageUnsupported.Code, "Home.Latitude");
		errors.Select(error => error.Message).Should().Equal("La langue est l'une de en, fr et nl.", "Déjà écrit");
		problem.Detail.Should().Be("Un problème de validation s'est produit.");
	}
	#endregion

	#region Header Tests
	/// <summary>
	/// Verifies that the answer carries the language it is written in and varies on <c>Accept-Language</c>.
	/// </summary>
	/// <param name="culture">The language.</param>
	[Theory]
	[InlineData("en")]
	[InlineData("fr")]
	[InlineData("nl")]
	public void Headers_ShouldNameTheLanguageAndVaryOnAcceptLanguage(string culture)
	{
		var problem = new ProblemDetails { Status = 404 };

		var context = Run(culture, problem);

		var headers = context.HttpContext.Response.Headers;
		headers.ContentLanguage.ToString().Should().Be(culture);
		headers.Vary.ToString().Should().Contain("Accept-Language");
	}

	/// <summary>
	/// Verifies that a result that is not a problem is left as it is, without language headers.
	/// </summary>
	[Fact]
	public void Result_ThatIsNotAProblem_ShouldBeLeftAlone()
	{
		var context = NewContext(new OkObjectResult("fine"));

		NewFilter().OnResultExecuting(context);

		context.HttpContext.Response.Headers.ContentLanguage.ToString().Should().BeEmpty();
		context.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be("fine");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Lists the errors that the domain and the server application declare as static fields of their <c>*Errors</c> classes.
	/// </summary>
	/// <returns>The errors.</returns>
	private static List<Error> DeclaredErrors()
	{
		var assemblies = new[] { typeof(AccountErrors).Assembly, typeof(ProfileErrors).Assembly };
		return assemblies
			.SelectMany(assembly => assembly.GetTypes())
			.Where(type => type.IsAbstract && type.IsSealed && type.Name.EndsWith("Errors", StringComparison.Ordinal))
			.SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
			.Where(field => field.FieldType == typeof(Error))
			.Select(field => (Error)field.GetValue(null)!)
			.ToList();
	}

	/// <summary>
	/// Runs the filter on a problem in a language.
	/// </summary>
	/// <param name="culture">The language of the request.</param>
	/// <param name="problem">The problem.</param>
	/// <returns>The context the filter ran on.</returns>
	private static ResultExecutingContext Run(string culture, ProblemDetails problem)
	{
		var previous = CultureInfo.CurrentUICulture;
		CultureInfo.CurrentUICulture = new CultureInfo(culture);
		try
		{
			var context = NewContext(new ObjectResult(problem) { StatusCode = problem.Status });
			NewFilter().OnResultExecuting(context);
			return context;
		}
		finally
		{
			CultureInfo.CurrentUICulture = previous;
		}
	}

	/// <summary>
	/// Builds the filter over the localizers of the framework, which find the resource files the way the host does.
	/// </summary>
	/// <returns>The filter.</returns>
	private static ProblemTextsFilter NewFilter()
	{
		var factory = new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance);
		return new ProblemTextsFilter(new StringLocalizer<ProblemTexts>(factory), new StringLocalizer<ErrorTexts>(factory));
	}

	/// <summary>
	/// Builds the context of a result about to run.
	/// </summary>
	/// <param name="result">The result.</param>
	/// <returns>The context.</returns>
	private static ResultExecutingContext NewContext(IActionResult result)
	{
		var action = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
		return new ResultExecutingContext(action, new List<IFilterMetadata>(), result, new object());
	}
	#endregion
}
