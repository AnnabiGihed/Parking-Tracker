using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Localization;
using Microsoft.Net.Http.Headers;
using ParkingTracker.ApiService.Resources;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ApiService.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the texts of every problem answer of a controller in the language of the request (ADR-0044, section 5). For an
///              <see cref="ObjectResult"/> that holds a <see cref="ProblemDetails"/> it sets the <c>title</c> from <c>ProblemTexts</c>
///              by the problem type or the status, the <c>detail</c> from <c>ErrorTexts</c> by the error code in <c>type</c>, and each
///              <c>validationErrors</c> message whose code has an entry in <c>ErrorTexts</c> (the messages of FluentValidation are
///              already in the request culture). A text that has <c>{0}</c> gets the identifiers that the original detail ends with (the area, source and status of stale data).
///              A code without an entry gets the generic text of its status, so the English
///              <c>Error.Message</c> is never sent; a problem without a detail stays without one. The <c>type</c> is not touched, so
///              clients and tests keep matching on it. The answer gets <c>Content-Language</c> and <c>Vary: Accept-Language</c>. The
///              automatic answer of model binding is covered for its title; its field messages come from the framework and stay as
///              they are. Answers that are written outside MVC (the rate limiter, the rejected request, the bearer challenge and the
///              exception handler) do not pass here, and the clients show their own text for them.
/// </summary>
public sealed class ProblemTextsFilter : IAlwaysRunResultFilter
{
	#region Constants
	/// <summary>
	/// The name of the extension that holds the validation errors of a problem answer, as Pivot writes it.
	/// </summary>
	private const string ValidationErrorsKey = "validationErrors";
	#endregion

	#region Fields
	/// <summary>
	/// The titles and the generic details.
	/// </summary>
	private readonly IStringLocalizer<ProblemTexts> problemTexts;

	/// <summary>
	/// The details by error code.
	/// </summary>
	private readonly IStringLocalizer<ErrorTexts> errorTexts;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ProblemTextsFilter"/> class.
	/// </summary>
	/// <param name="problemTexts">The titles and the generic details.</param>
	/// <param name="errorTexts">The details by error code.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ProblemTextsFilter(IStringLocalizer<ProblemTexts> problemTexts, IStringLocalizer<ErrorTexts> errorTexts)
	{
		ArgumentNullException.ThrowIfNull(problemTexts);
		ArgumentNullException.ThrowIfNull(errorTexts);
		this.problemTexts = problemTexts;
		this.errorTexts = errorTexts;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	public void OnResultExecuting(ResultExecutingContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		if (context.Result is not ObjectResult { Value: ProblemDetails problem })
		{
			return;
		}

		problem.Title = ChooseTitle(problem) ?? problem.Title;
		if (problem.Detail is not null)
		{
			problem.Detail = ChooseDetail(problem);
		}

		TranslateValidationErrors(problem);
		var headers = context.HttpContext.Response.Headers;
		headers.ContentLanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
		headers.Append(HeaderNames.Vary, HeaderNames.AcceptLanguage);
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	public void OnResultExecuted(ResultExecutedContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Chooses the title: the one of the problem type when the type has its own, else the one of the status.
	/// </summary>
	/// <param name="problem">The problem.</param>
	/// <returns>The title in the culture of the request, or <see langword="null"/> when the status has no title of its own and the problem keeps its title.</returns>
	private string? ChooseTitle(ProblemDetails problem)
	{
		var key = problem.Type switch
		{
			PublishedDataErrors.StaleCode => "TitleParkingDataStale",
			PublishedDataErrors.BoxTooLargeCode => "TitleBoxTooLarge",
			_ => TitleKeyOf(problem),
		};

		return key is null ? null : problemTexts[key].Value;
	}

	/// <summary>
	/// Names the title entry of a problem by its status; a 400 is a validation error when it carries validation errors, and the
	/// automatic answer of model binding when it is a <see cref="ValidationProblemDetails"/>.
	/// </summary>
	/// <param name="problem">The problem.</param>
	/// <returns>The key in <c>ProblemTexts</c>, or <see langword="null"/> when the status has none.</returns>
	private static string? TitleKeyOf(ProblemDetails problem)
	{
		return problem.Status switch
		{
			StatusCodes.Status400BadRequest when problem is ValidationProblemDetails => "TitleModelValidation",
			StatusCodes.Status400BadRequest when problem.Extensions.ContainsKey(ValidationErrorsKey) => "TitleValidationError",
			StatusCodes.Status400BadRequest => "TitleBadRequest",
			StatusCodes.Status401Unauthorized => "TitleUnauthorized",
			StatusCodes.Status403Forbidden => "TitleForbidden",
			StatusCodes.Status404NotFound => "TitleNotFound",
			StatusCodes.Status409Conflict => "TitleConflict",
			StatusCodes.Status412PreconditionFailed => "TitlePreconditionFailed",
			StatusCodes.Status413PayloadTooLarge => "TitlePayloadTooLarge",
			StatusCodes.Status428PreconditionRequired => "TitlePreconditionRequired",
			StatusCodes.Status500InternalServerError => "TitleInternalServerError",
			StatusCodes.Status503ServiceUnavailable => "TitleServiceUnavailable",
			_ => null,
		};
	}

	/// <summary>
	/// Chooses the detail: the text of the error code in <c>type</c>, else the generic text of the status.
	/// </summary>
	/// <param name="problem">The problem.</param>
	/// <returns>The detail in the culture of the request.</returns>
	private string ChooseDetail(ProblemDetails problem)
	{
		if (problem.Type is { Length: > 0 } code)
		{
			var text = errorTexts[code, TechnicalPartOf(problem.Detail)];
			if (!text.ResourceNotFound)
			{
				return text.Value;
			}
		}

		return problemTexts[GenericDetailKeyOf(problem.Status)].Value;
	}

	/// <summary>
	/// Reads the part of a detail that is not language: the identifiers after the last colon, such as the area, source and status
	/// that are out of date. A text of <c>ErrorTexts</c> places it where it has <c>{0}</c>; the other texts ignore it.
	/// </summary>
	/// <param name="detail">The detail the problem carries.</param>
	/// <returns>The text after the last colon without its closing period, or the whole detail when it has no colon.</returns>
	private static string TechnicalPartOf(string? detail)
	{
		var text = detail ?? string.Empty;
		var start = text.LastIndexOf(": ", StringComparison.Ordinal);
		return (start < 0 ? text : text[(start + 2)..]).TrimEnd('.');
	}

	/// <summary>
	/// Names the generic detail entry of a status.
	/// </summary>
	/// <param name="status">The status, or <see langword="null"/> when the problem has none.</param>
	/// <returns>The key in <c>ProblemTexts</c>.</returns>
	private static string GenericDetailKeyOf(int? status)
	{
		return status switch
		{
			StatusCodes.Status400BadRequest => "DetailBadRequest",
			StatusCodes.Status401Unauthorized => "DetailUnauthorized",
			StatusCodes.Status403Forbidden => "DetailForbidden",
			StatusCodes.Status404NotFound => "DetailNotFound",
			StatusCodes.Status409Conflict => "DetailConflict",
			StatusCodes.Status412PreconditionFailed => "DetailPreconditionFailed",
			StatusCodes.Status413PayloadTooLarge => "DetailPayloadTooLarge",
			StatusCodes.Status428PreconditionRequired => "DetailPreconditionRequired",
			StatusCodes.Status500InternalServerError => "DetailInternalServerError",
			StatusCodes.Status503ServiceUnavailable => "DetailServiceUnavailable",
			_ => "DetailOther",
		};
	}

	/// <summary>
	/// Replaces the message of each validation error whose code has an entry in <c>ErrorTexts</c>; the others keep the message they
	/// have, which FluentValidation wrote in the culture of the request.
	/// </summary>
	/// <param name="problem">The problem.</param>
	private void TranslateValidationErrors(ProblemDetails problem)
	{
		if (!problem.Extensions.TryGetValue(ValidationErrorsKey, out var value) || value is not IReadOnlyCollection<Error> errors)
		{
			return;
		}

		problem.Extensions[ValidationErrorsKey] = errors.Select(Translate).ToList();
	}

	/// <summary>
	/// Gives a validation error the text of its code when there is one.
	/// </summary>
	/// <param name="error">The error.</param>
	/// <returns>The same error, or a copy with the text in the culture of the request.</returns>
	private Error Translate(Error error)
	{
		var text = errorTexts[error.Code];
		return text.ResourceNotFound ? error : new Error(error.Code, text.Value);
	}
	#endregion
}
