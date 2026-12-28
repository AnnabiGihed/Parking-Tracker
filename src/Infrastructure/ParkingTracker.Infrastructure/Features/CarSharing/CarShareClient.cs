using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Infrastructure.Features.Accounts;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Calls <c>/api/v1/me/car-share</c> (ADR-0058). The code travels in bodies only, never in an address.
/// </summary>
internal sealed class CarShareClient : ICarShareClient
{
	#region Constants
	/// <summary>
	/// The route of the shared car.
	/// </summary>
	private const string Route = "api/v1/me/car-share";

	/// <summary>
	/// The route of the answer about the shared car.
	/// </summary>
	private const string AnswerRoute = "api/v1/me/parking-session/answer";

	/// <summary>
	/// The start of the server's codes of the shared car.
	/// </summary>
	private const string CodePrefix = "CarShare."; // not-user-text: contract value
	#endregion

	#region Fields
	/// <summary>
	/// The client of the account API.
	/// </summary>
	private readonly HttpClient http;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareClient"/> class.
	/// </summary>
	/// <param name="http">The client of the account API.</param>
	/// <exception cref="ArgumentNullException"><paramref name="http"/> is <see langword="null"/>.</exception>
	public CarShareClient(HttpClient http)
	{
		ArgumentNullException.ThrowIfNull(http);
		this.http = http;
	}
	#endregion

	#region ICarShareClient Implementation
	/// <inheritdoc />
	public Task<Result<CarAnswer>> GetAnswerAsync(CancellationToken cancellationToken = default)
	{
		return SendAsync(
			new HttpRequestMessage(HttpMethod.Get, AnswerRoute),
			async response =>
			{
				if (!response.IsSuccessStatusCode)
				{
					return Result.Failure<CarAnswer>(AccountErrors.Server());
				}

				var body = await response.Content.ReadFromJsonAsync(CarShareJsonContext.Default.CarAnswerResponse, cancellationToken).ConfigureAwait(false);
				return ToAnswer(body);
			},
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<CarShareStatus>> GetAsync(CancellationToken cancellationToken = default)
	{
		return SendAsync(
			new HttpRequestMessage(HttpMethod.Get, Route),
			async response => response.StatusCode == HttpStatusCode.NotFound
				? Result.Success(new CarShareStatus(CarShareRole.None, null, null))
				: await ReadStatusAsync(response, cancellationToken).ConfigureAwait(false),
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<CarShareCode>> CreateCodeAsync(CancellationToken cancellationToken = default)
	{
		return SendAsync(
			new HttpRequestMessage(HttpMethod.Post, Route + "/code"),
			async response =>
			{
				if (!response.IsSuccessStatusCode)
				{
					return Result.Failure<CarShareCode>(await ErrorOfAsync(response, cancellationToken).ConfigureAwait(false));
				}

				var body = await response.Content.ReadFromJsonAsync(CarShareJsonContext.Default.CarShareCodeResponse, cancellationToken).ConfigureAwait(false);
				return body?.Code is null ? Result.Failure<CarShareCode>(AccountErrors.Server()) : new CarShareCode(body.Code, body.ExpiresAt);
			},
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<CarShareStatus>> JoinAsync(string code, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(code);
		var request = new HttpRequestMessage(HttpMethod.Post, Route + "/join") { Content = JsonContent.Create(new JoinCarShareRequest(code), CarShareJsonContext.Default.JoinCarShareRequest) };
		return SendAsync(
			request,
			async response => response.StatusCode == HttpStatusCode.BadRequest
				? Result.Failure<CarShareStatus>(new Error(CarShareFailures.CodeInvalid, string.Empty))
				: await ReadStatusAsync(response, cancellationToken).ConfigureAwait(false),
			cancellationToken);
	}

	/// <inheritdoc />
	public async Task<Result> StopAsync(CancellationToken cancellationToken = default)
	{
		var stopped = await SendAsync(
			new HttpRequestMessage(HttpMethod.Delete, Route),
			async response => response.IsSuccessStatusCode
				? Result.Success(true)
				: Result.Failure<bool>(await ErrorOfAsync(response, cancellationToken).ConfigureAwait(false)),
			cancellationToken).ConfigureAwait(false);
		return stopped.IsSuccess ? Result.Success() : Result.Failure(stopped.Error);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads an answer; one this version does not understand is no answer.
	/// </summary>
	/// <param name="body">The body.</param>
	/// <returns>The answer, or a failure.</returns>
	private static Result<CarAnswer> ToAnswer(CarAnswerResponse? body)
	{
		if (body?.Cautions is null || ToVerdict(body.Verdict) is not { } verdict)
		{
			return Result.Failure<CarAnswer>(AccountErrors.Server());
		}

		try
		{
			var rule = body.Rule is null ? null : ParkingDataApiMapper.ToDomain(body.Rule);
			return new CarAnswer(body.ParkedAt, verdict, ToVerdict(body.PaidHoursVerdict), rule, body.Cautions);
		}
		catch (FormatException)
		{
			return Result.Failure<CarAnswer>(AccountErrors.Server());
		}
	}

	/// <summary>
	/// Reads the name of a verdict.
	/// </summary>
	/// <param name="name">The name, or <see langword="null"/>.</param>
	/// <returns>The verdict, or <see langword="null"/> for no or an unknown name.</returns>
	private static Verdict? ToVerdict(string? name) => Enum.TryParse<Verdict>(name, ignoreCase: false, out var verdict) && Enum.IsDefined(verdict) ? verdict : null;

	/// <summary>
	/// Reads a status.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the status, or the failure of the answer.</returns>
	private static async Task<Result<CarShareStatus>> ReadStatusAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		if (!response.IsSuccessStatusCode)
		{
			return Result.Failure<CarShareStatus>(await ErrorOfAsync(response, cancellationToken).ConfigureAwait(false));
		}

		var body = await response.Content.ReadFromJsonAsync(CarShareJsonContext.Default.CarShareResponse, cancellationToken).ConfigureAwait(false);
		return body is not null && Enum.TryParse<CarShareRole>(body.Role, ignoreCase: false, out var role) && Enum.IsDefined(role) && (role == CarShareRole.None || !string.IsNullOrEmpty(body.ShareKey))
			? new CarShareStatus(role, body.JoinedOn, body.CodeExpiresAt, body.ShareKey)
			: Result.Failure<CarShareStatus>(AccountErrors.Server());
	}

	/// <summary>
	/// Turns a failed answer into an error: the server's code of the shared car when it sends one.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the error.</returns>
	private static async Task<Error> ErrorOfAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		switch (response.StatusCode)
		{
			case HttpStatusCode.Unauthorized:
				return AccountErrors.NotSignedIn();
			case HttpStatusCode.TooManyRequests:
				return new Error(CarShareFailures.TooManyRequests, string.Empty);
			case HttpStatusCode.ServiceUnavailable:
				return new Error(CarShareFailures.Unavailable, string.Empty);
			case HttpStatusCode.NotFound:
			case HttpStatusCode.Conflict:
				var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
				var code = TypeOf(text);
				return code?.StartsWith(CodePrefix, StringComparison.Ordinal) == true ? new Error(code, string.Empty) : AccountErrors.Server();
			default:
				return AccountErrors.Server();
		}
	}

	/// <summary>
	/// Reads the <c>type</c> of a problem body.
	/// </summary>
	/// <param name="body">The body.</param>
	/// <returns>The type, or <see langword="null"/>.</returns>
	private static string? TypeOf(string body)
	{
		try
		{
			using var document = JsonDocument.Parse(body);
			return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
				? type.GetString()
				: null;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	/// <summary>
	/// Sends a request and reads its answer, with the failures of the connection turned into errors.
	/// </summary>
	/// <typeparam name="T">What the answer holds.</typeparam>
	/// <param name="request">The request.</param>
	/// <param name="read">Reads the answer.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the outcome.</returns>
	private async Task<Result<T>> SendAsync<T>(HttpRequestMessage request, Func<HttpResponseMessage, Task<Result<T>>> read, CancellationToken cancellationToken)
	{
		using (request)
		{
			try
			{
				using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
				return await read(response).ConfigureAwait(false);
			}
			catch (HttpRequestException exception)
			{
				return Result.Failure<T>(exception is TokenRefreshException refresh ? refresh.Error : AccountErrors.Network());
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				return Result.Failure<T>(AccountErrors.Network());
			}
			catch (JsonException)
			{
				return Result.Failure<T>(AccountErrors.Server());
			}
		}
	}
	#endregion
}
