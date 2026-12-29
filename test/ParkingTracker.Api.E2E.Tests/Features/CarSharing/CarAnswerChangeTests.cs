using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Api.E2E.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Over the real database, verifies that an answer for a shared car never is of a car that changed while it was worked out
///              (ADR-0058). The engine is a double that lets the owner act while it decides.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CarAnswerChangeTests
{
	#region Constants
	/// <summary>
	/// The route of the answer.
	/// </summary>
	private const string AnswerRoute = "/api/v1/me/parking-session/answer";

	/// <summary>
	/// The route of the parked car.
	/// </summary>
	private const string SessionRoute = "/api/v1/me/parking-session";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarAnswerChangeTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CarAnswerChangeTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Change Tests
	/// <summary>
	/// Verifies that a car the owner moves while it is decided for, keeping its parking time, is decided for again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Answer_CarMovedWhileDeciding_ShouldDecideForTheNewPlace()
	{
		var engine = new ActingEngine();
		await using var harness = await StartAsync(engine);
		var (owner, member, car, tag) = await ShareAndParkAsync(harness);
		var moved = car with { Latitude = 50.84 };
		engine.WhileFirstDeciding = () => SendAsync(harness, HttpMethod.Put, SessionRoute, owner, moved, tag);

		var answer = await SendAsync(harness, HttpMethod.Get, AnswerRoute, member);

		engine.Places.Select(place => place.Latitude).Should().Equal(car.Latitude, moved.Latitude);
		(await answer.Content.ReadFromJsonAsync<CarAnswerResponse>())!.Verdict.Should().Be("Pay");
	}

	/// <summary>
	/// Verifies that a car the owner clears while it is decided for gets no answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Answer_CarClearedWhileDeciding_ShouldAnswerNoCar()
	{
		var engine = new ActingEngine();
		await using var harness = await StartAsync(engine);
		var (owner, member, _, tag) = await ShareAndParkAsync(harness);
		engine.WhileFirstDeciding = () => SendAsync(harness, HttpMethod.Delete, SessionRoute, owner, tag: tag);

		var answer = await SendAsync(harness, HttpMethod.Get, AnswerRoute, member);

		answer.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await answer.Content.ReadAsStringAsync()).Should().Contain("ParkingSession.NotFound");
	}

	/// <summary>
	/// Verifies that a share that ends while the car is decided for gives no answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Answer_ShareEndedWhileDeciding_ShouldAnswerNotMember()
	{
		var engine = new ActingEngine();
		await using var harness = await StartAsync(engine);
		var (owner, member, _, _) = await ShareAndParkAsync(harness);
		engine.WhileFirstDeciding = () => SendAsync(harness, HttpMethod.Delete, "/api/v1/me/car-share", owner);

		var answer = await SendAsync(harness, HttpMethod.Get, AnswerRoute, member);

		answer.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await answer.Content.ReadAsStringAsync()).Should().Contain("CarShare.NotMember");
	}

	/// <summary>
	/// Verifies the premise of the untracked read: the context tracks what it queries, as Entity Framework does by default.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Context_ShouldTrackWhatItQueries()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var scope = harness.Factory.Services.CreateAsyncScope();

		scope.ServiceProvider.GetRequiredService<ParkingDataDbContext>().ChangeTracker.QueryTrackingBehavior.Should().Be(QueryTrackingBehavior.TrackAll);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the API with sharing on and the engine double.
	/// </summary>
	/// <param name="engine">The double.</param>
	/// <returns>The harness.</returns>
	private Task<SignInHarness> StartAsync(ActingEngine engine)
	{
		return SignInHarness.StartAsync(
			server,
			settings: new Dictionary<string, string?>(StringComparer.Ordinal) { ["CarSharing:Enabled"] = "true" },
			configureServices: services =>
			{
				_ = services.RemoveAll<IPublishedDecisionEngine>();
				_ = services.AddSingleton<IPublishedDecisionEngine>(engine);
			});
	}

	/// <summary>
	/// Lets a second account join the owner's car and parks it.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The access tokens, the car and its entity tag.</returns>
	private static async Task<(string Owner, string Member, ParkingSessionDocument Car, string Tag)> ShareAndParkAsync(SignInHarness harness)
	{
		var owner = (await harness.SignInAsync("owner").ConfigureAwait(false)).AccessToken;
		var member = (await harness.SignInAsync("member").ConfigureAwait(false)).AccessToken;
		var made = await SendAsync(harness, HttpMethod.Post, "/api/v1/me/car-share/code", owner).ConfigureAwait(false);
		var code = (await made.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CarShareCodeResponse>().ConfigureAwait(false))!.Code;
		_ = (await SendAsync(harness, HttpMethod.Post, "/api/v1/me/car-share/join", member, new JoinCarShareRequest(code)).ConfigureAwait(false)).EnsureSuccessStatusCode();
		var car = new ParkingSessionDocument(DateTimeOffset.UtcNow.AddMinutes(-1), 50.83, 4.36, null, null, null, null, true);
		var parked = (await SendAsync(harness, HttpMethod.Put, SessionRoute, owner, car).ConfigureAwait(false)).EnsureSuccessStatusCode();
		return (owner, member, car, parked.Headers.ETag!.Tag);
	}

	/// <summary>
	/// Sends one request. A <c>PUT</c> without a tag creates; with one it replaces.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="method">The method.</param>
	/// <param name="route">The route.</param>
	/// <param name="accessToken">The account.</param>
	/// <param name="body">The body, or <see langword="null"/>.</param>
	/// <param name="tag">The entity tag to match, or <see langword="null"/>.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> SendAsync(SignInHarness harness, HttpMethod method, string route, string accessToken, object? body = null, string? tag = null)
	{
		var request = new HttpRequestMessage(method, route);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		if (body is not null)
		{
			request.Content = JsonContent.Create(body, body.GetType());
		}

		if (tag is not null)
		{
			_ = request.Headers.TryAddWithoutValidation("If-Match", tag);
		}
		else if (method == HttpMethod.Put)
		{
			_ = request.Headers.TryAddWithoutValidation("If-None-Match", "*");
		}

		return harness.Client.SendAsync(request);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : An engine that lets something happen during its first decision, which says free, and says pay afterwards.
	/// </summary>
	private sealed class ActingEngine : IPublishedDecisionEngine
	{
		#region Properties
		/// <summary>
		/// Gets or sets what happens during the first decision.
		/// </summary>
		public Func<Task<HttpResponseMessage>>? WhileFirstDeciding { get; set; }

		/// <summary>
		/// Gets the places decided for.
		/// </summary>
		public List<GeoPoint> Places { get; } = [];
		#endregion

		#region IPublishedDecisionEngine Implementation
		/// <inheritdoc />
		public async Task<Result<SpotDecision>> DecideAsync(CardDocument? card, GeoPoint point, double? accuracyMeters, CancellationToken cancellationToken)
		{
			Places.Add(point);
			if (Places.Count > 1)
			{
				return Result.Success(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.PayZone)));
			}

			_ = (await WhileFirstDeciding!().ConfigureAwait(false)).EnsureSuccessStatusCode();
			return Result.Success(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.FreeZone)));
		}
		#endregion
	}
	#endregion
}
