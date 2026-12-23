using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Authentication.Tokens;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;
using ParkingTracker.Contracts.Features.Sessions;
using Pivot.Framework.Containers.AspNetCore.ReverseProxy;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="AdminApiClient"/> and <see cref="SessionApiClient"/> as <see cref="AdminApiRegistration"/> builds them,
///              behind the retry handler the service defaults put on every client, with the network replaced by a <see cref="StubHandler"/>:
///              the headers they send, the single retry after a 401, how answers become results, and no retry of a failed call.
/// </summary>
public sealed class AdminApiClientTests
{
	#region Constants
	/// <summary>
	/// The session of the signed-in test visitor.
	/// </summary>
	private const string SessionId = "session-1";
	#endregion

	#region Fields
	/// <summary>
	/// The broker the client asks for tokens.
	/// </summary>
	private readonly IAdminTokenBroker broker = Substitute.For<IAdminTokenBroker>();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminApiClientTests"/> class.
	/// </summary>
	public AdminApiClientTests()
	{
		broker.GetAccessTokenAsync(SessionId, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Result.Success("access-1"));
		broker.RefreshAfterRejectionAsync(SessionId, "access-1", Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Result.Success("access-2"));
	}
	#endregion

	#region Request Tests
	/// <summary>
	/// Verifies that a call carries the bearer token, the proxy key and the visitor's address, and goes to the API's versioned route.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAreas_ShouldSendTheTokenTheProxyKeyAndTheVisitorAddress()
	{
		var handler = new StubHandler((_, _) => Json(new AdminAreasResponse([])));
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<IAdminApiClient>().GetAreasAsync(CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		var request = handler.Received.Should().ContainSingle().Subject;
		request.Uri.ToString().Should().Be("http://parking-api.test:8080/api/v1/admin/areas");
		request.Headers["Authorization"].Should().Be("Bearer access-1");
		request.Headers["X-Forwarded-For"].Should().Be("203.0.113.5");
		request.Headers["X-PT-Proxy-Key"].Should().Be("proxy-key");
	}

	/// <summary>
	/// Verifies that the filters of a run list become the query of the request, with the page.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetRuns_ShouldPutTheFiltersAndThePageInTheQuery()
	{
		var handler = new StubHandler((_, _) => Json(new RefreshRunsResponse([], 2, 25, 0)));
		await using var provider = Build(handler);

		_ = await provider.GetRequiredService<IAdminApiClient>().GetRunsAsync(new RunFilter { Area = "BE-BRU", Status = "Failed", Page = 2 }, CancellationToken.None);

		var uri = handler.Received.Single().Uri;
		uri.AbsolutePath.Should().Be("/api/v1/admin/refresh-runs");
		uri.Query.Should().Contain("area=BE-BRU").And.Contain("status=Failed").And.Contain("page=2");
	}

	/// <summary>
	/// Verifies that the availability totals are read from their route with the number of days in the query.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAvailabilityTotals_ShouldPutTheDaysInTheQuery()
	{
		var handler = new StubHandler((_, _) => Json(new AvailabilityTotalsResponse(14, [])));
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<IAdminApiClient>().GetAvailabilityTotalsAsync(14, CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		var uri = handler.Received.Single().Uri;
		uri.AbsolutePath.Should().Be("/api/v1/admin/availability/totals");
		uri.Query.Should().Be("?days=14");
	}

	/// <summary>
	/// Verifies that a refresh request sends its request identifier and job as the body.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RequestRefresh_ShouldPostTheRequestIdentifier()
	{
		var handler = StubHandler.Always(HttpStatusCode.Accepted);
		await using var provider = Build(handler);
		var requestId = Guid.NewGuid();

		var result = await provider.GetRequiredService<IAdminApiClient>().RequestRefreshAsync("BE-BRU", new RequestRefreshRequest(requestId, "Daily"), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		var request = handler.Received.Single();
		request.Method.Should().Be(HttpMethod.Post);
		request.Uri.AbsolutePath.Should().Be("/api/v1/admin/areas/BE-BRU/refresh-requests");
		request.Body.Should().Contain(requestId.ToString("D")).And.Contain("\"job\":\"Daily\"");
	}
	#endregion

	#region Retry Tests
	/// <summary>
	/// Verifies that a 401 renews the token once and sends the call a second time with the new token.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Unauthorized_ShouldRefreshOnceAndRetryOnce()
	{
		var handler = new StubHandler((_, count) => count == 1 ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : Json(new AdminAlertsResponse([])));
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<IAdminApiClient>().GetAlertsAsync(CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		handler.Received.Select(request => request.Headers["Authorization"]).Should().Equal("Bearer access-1", "Bearer access-2");
		await broker.Received(1).RefreshAfterRejectionAsync(SessionId, "access-1", "203.0.113.5", Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a second 401 is answered as a refusal, without a third call.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_UnauthorizedTwice_ShouldBeRefused()
	{
		var handler = StubHandler.Always(HttpStatusCode.Unauthorized);
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<IAdminApiClient>().GetAlertsAsync(CancellationToken.None);

		result.Error.Code.Should().Be(AdminApiErrors.RefusedCode);
		handler.Received.Should().HaveCount(2);
	}

	/// <summary>
	/// Verifies that a server error is not retried: the retry handler of the service defaults is off for these clients.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_ServerError_ShouldBeSentOnce()
	{
		var handler = StubHandler.Always(HttpStatusCode.InternalServerError);
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<IAdminApiClient>().GetAlertsAsync(CancellationToken.None);

		result.Error.Code.Should().Be(AdminApiErrors.UnavailableCode);
		handler.Received.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a refresh is sent once even when the API fails, because a repeated refresh token would revoke the family.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_ServerError_ShouldBeSentOnce()
	{
		var handler = StubHandler.Always(HttpStatusCode.ServiceUnavailable);
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<ISessionApi>().RefreshAsync("refresh-1", "203.0.113.5", CancellationToken.None);

		result.Error.Code.Should().Be(AdminApiErrors.UnavailableCode);
		handler.Received.Should().ContainSingle();
		handler.Received[0].Headers["X-Forwarded-For"].Should().Be("203.0.113.5");
		handler.Received[0].Headers["X-PT-Proxy-Key"].Should().Be("proxy-key");
		handler.Received[0].Body.Should().Contain("refresh-1");
	}

	/// <summary>
	/// Verifies that a visitor without a session is answered as signed out, without a call to the API.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_NoSession_ShouldBeSignedOutWithoutACall()
	{
		var handler = StubHandler.Always(HttpStatusCode.OK);
		await using var provider = Build(handler, signedIn: false);

		var result = await provider.GetRequiredService<IAdminApiClient>().GetAlertsAsync(CancellationToken.None);

		result.Error.Code.Should().Be(AdminApiErrors.SignedOutCode);
		handler.Received.Should().BeEmpty();
	}
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that a 400 with field errors puts the messages of the API in the failure, as the schedule editor shows them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChangeSchedule_BadRequest_ShouldCarryTheMessagesOfTheApi()
	{
		var handler = new StubHandler((_, _) => new HttpResponseMessage(HttpStatusCode.BadRequest)
		{
			Content = JsonContent.Create(new { title = "Validation", errors = new Dictionary<string, string[]>(StringComparer.Ordinal) { ["cron"] = ["Run it at most once a day."] } }),
		});
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<IAdminApiClient>().ChangeScheduleAsync("BE-BRU", "Daily", new ChangeScheduleRequest("* * * * *", true), CancellationToken.None);

		result.Error.Code.Should().Be(AdminApiErrors.ValidationCode);
		result.Error.Message.Should().Be("Run it at most once a day.");
		handler.Received.Single().Method.Should().Be(HttpMethod.Put);
	}

	/// <summary>
	/// Verifies how the other statuses of the API become failures.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <param name="code">The error code expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.NotFound, AdminApiErrors.NotFoundCode)]
	[InlineData(HttpStatusCode.Conflict, AdminApiErrors.ConflictCode)]
	[InlineData(HttpStatusCode.TooManyRequests, AdminApiErrors.TooManyRequestsCode)]
	[InlineData(HttpStatusCode.Forbidden, AdminApiErrors.RefusedCode)]
	[InlineData(HttpStatusCode.BadGateway, AdminApiErrors.UnavailableCode)]
	public async Task Approve_ErrorStatus_ShouldMapToTheFailure(HttpStatusCode status, string code)
	{
		var handler = StubHandler.Always(status);
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<IAdminApiClient>().ApproveDatasetAsync(Guid.NewGuid(), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(code);
	}

	/// <summary>
	/// Verifies that a network failure is answered as an unavailable API, not thrown to the page.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_NetworkFailure_ShouldBeUnavailable()
	{
		var handler = new StubHandler((_, _) => throw new HttpRequestException("down"));
		await using var provider = Build(handler);

		var result = await provider.GetRequiredService<IAdminApiClient>().GetAlertsAsync(CancellationToken.None);

		result.Error.Code.Should().Be(AdminApiErrors.UnavailableCode);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the clients the way the host does, behind the standard retry handler, with the network replaced.
	/// </summary>
	/// <param name="handler">The handler that stands for the API.</param>
	/// <param name="signedIn">Whether the visitor has a session.</param>
	/// <returns>The service provider.</returns>
	private ServiceProvider Build(HttpMessageHandler handler, bool signedIn = true)
	{
		var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["AdminApi:BaseAddress"] = "http://parking-api.test:8080/" }).Build();
		var visitor = new VisitorAddress(Substitute.For<IHttpContextAccessor>());
		visitor.Capture("203.0.113.5");
		var identity = signedIn ? new ClaimsIdentity([new Claim(AdminClaims.SessionId, SessionId)], "test") : new ClaimsIdentity();
		var authentication = Substitute.For<AuthenticationStateProvider>();
		authentication.GetAuthenticationStateAsync().Returns(new AuthenticationState(new ClaimsPrincipal(identity)));
		var services = new ServiceCollection();
		var environment = Substitute.For<IHostEnvironment>();
		environment.EnvironmentName.Returns(Environments.Production);
		_ = services.AddLogging().AddSingleton(environment);
		_ = services.ConfigureHttpClientDefaults(builder => builder.AddStandardResilienceHandler());
		_ = services.Configure<ReverseProxyTrustOptions>(options => options.Key = "proxy-key");
		_ = services.AddSingleton(broker).AddSingleton(visitor).AddSingleton(authentication);
		_ = services.AddAdminApi(configuration);
		_ = services.AddHttpClient<ISessionApi, SessionApiClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
		_ = services.AddHttpClient<IAdminApiClient, AdminApiClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
		return services.BuildServiceProvider();
	}

	/// <summary>
	/// Creates a 200 answer with a JSON body.
	/// </summary>
	/// <typeparam name="T">The type of the body.</typeparam>
	/// <param name="body">The body.</param>
	/// <returns>The answer.</returns>
	private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body, options: ApiRequests.Json) };
	#endregion
}
