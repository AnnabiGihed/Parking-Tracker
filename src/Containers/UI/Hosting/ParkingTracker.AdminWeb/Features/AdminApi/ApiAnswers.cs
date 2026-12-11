using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ParkingTracker.AdminWeb.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the answer of the API into a Pivot <see cref="Result"/>: a success status carries the value, every other status
///              becomes one of the <see cref="AdminApiErrors"/>. A 400 keeps what the API said (the schedule rule, for example) so the
///              page can show it. Nothing here throws for a status, an unreadable body or a network failure; only a cancel by the
///              caller passes through.
/// </summary>
public static class ApiAnswers
{
	#region Public Methods
	/// <summary>
	/// Reads the answer of a call that returns a value.
	/// </summary>
	/// <typeparam name="T">The contract record of the answer.</typeparam>
	/// <param name="response">The HTTP answer.</param>
	/// <param name="cancellationToken">A token to cancel the reading.</param>
	/// <returns>The value on success, else the failure of the status.</returns>
	public static async Task<Result<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(response);
		if (!response.IsSuccessStatusCode)
		{
			var error = await ErrorOfAsync(response, cancellationToken).ConfigureAwait(false);
			return AdminApiErrors.Failure<T>(error);
		}

		try
		{
			var value = await response.Content.ReadFromJsonAsync<T>(ApiRequests.Json, cancellationToken).ConfigureAwait(false);
			return value is null ? AdminApiErrors.Failure<T>(AdminApiErrors.Unavailable()) : Result.Success(value);
		}
		catch (JsonException)
		{
			return AdminApiErrors.Failure<T>(AdminApiErrors.Unavailable());
		}
	}

	/// <summary>
	/// Reads the answer of a call that returns no value (204 or 202).
	/// </summary>
	/// <param name="response">The HTTP answer.</param>
	/// <param name="cancellationToken">A token to cancel the reading.</param>
	/// <returns>Success for a success status, else the failure of the status.</returns>
	public static async Task<Result> ReadNothingAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(response);
		if (response.IsSuccessStatusCode)
		{
			return Result.Success();
		}

		var error = await ErrorOfAsync(response, cancellationToken).ConfigureAwait(false);
		return AdminApiErrors.Failure(error);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Maps a failed status to its error.
	/// </summary>
	/// <param name="response">The failed answer.</param>
	/// <param name="cancellationToken">A token to cancel the reading of a 400 body.</param>
	/// <returns>The error.</returns>
	private static async Task<Error> ErrorOfAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		return response.StatusCode switch
		{
			HttpStatusCode.BadRequest => AdminApiErrors.Validation(await ProblemTextAsync(response, cancellationToken).ConfigureAwait(false)),
			HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AdminApiErrors.Refused(),
			HttpStatusCode.NotFound => AdminApiErrors.NotFound(),
			HttpStatusCode.Conflict => AdminApiErrors.Conflict(),
			HttpStatusCode.TooManyRequests => AdminApiErrors.TooManyRequests(),
			_ => AdminApiErrors.Unavailable(),
		};
	}

	/// <summary>
	/// Reads the sentences of a problem document: the messages per field when there are any, else its detail or title.
	/// </summary>
	/// <param name="response">The 400 answer.</param>
	/// <param name="cancellationToken">A token to cancel the reading.</param>
	/// <returns>The text to show, never empty.</returns>
	private static async Task<string> ProblemTextAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		var fallback = ApiErrorTexts.InvalidRequest;
		try
		{
			using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
			var messages = FieldMessages(document.RootElement);
			if (messages.Count > 0)
			{
				return string.Join(' ', messages);
			}

			return TextOf(document.RootElement, "detail") ?? TextOf(document.RootElement, "title") ?? fallback;
		}
		catch (JsonException)
		{
			return fallback;
		}
	}

	/// <summary>
	/// Collects the messages of the <c>errors</c> object of a validation problem.
	/// </summary>
	/// <param name="root">The problem document.</param>
	/// <returns>The messages, empty when the document has none.</returns>
	private static List<string> FieldMessages(JsonElement root)
	{
		var messages = new List<string>();
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Object)
		{
			return messages;
		}

		foreach (var field in errors.EnumerateObject().Where(field => field.Value.ValueKind == JsonValueKind.Array))
		{
			messages.AddRange(field.Value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!));
		}

		return messages;
	}

	/// <summary>
	/// Reads a text property of a problem document.
	/// </summary>
	/// <param name="root">The problem document.</param>
	/// <param name="name">The property name.</param>
	/// <returns>The text, or <see langword="null"/> when absent or empty.</returns>
	private static string? TextOf(JsonElement root, string name)
	{
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}

		return string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString();
	}
	#endregion
}
