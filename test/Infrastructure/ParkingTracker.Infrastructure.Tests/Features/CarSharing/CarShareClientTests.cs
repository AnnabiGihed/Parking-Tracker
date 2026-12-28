using System.Net;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Infrastructure.Features.CarSharing;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests how the answers about the shared car become statuses and failures (ADR-0058).
/// </summary>
public sealed class CarShareClientTests
{
	#region Status Tests
	/// <summary>
	/// Verifies that a server without the endpoints answers as one where nothing is shared.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_OlderServer_ShouldSayNothingIsShared()
	{
		var result = await Client(HttpStatusCode.NotFound, string.Empty).GetAsync();

		result.Value.Role.Should().Be(CarShareRole.None);
	}

	/// <summary>
	/// Verifies that the side and the join date are read.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetAsync_Member_ShouldReadTheSide()
	{
		var result = await Client(HttpStatusCode.OK, """{"role":"Member","joinedOn":"2026-12-01","codeExpiresAt":null,"shareKey":"k1"}""").GetAsync();

		result.Value.Should().Be(new CarShareStatus(CarShareRole.Member, new DateOnly(2026, 12, 1), null, "k1"));
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a shared side without the key of its share is not accepted.
	/// </summary>
	/// <param name="role">The side.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData("Member")]
	[InlineData("Owner")]
	public async Task GetAsync_SharedWithoutAKey_ShouldFail(string role)
	{
		var result = await Client(HttpStatusCode.OK, $$"""{"role":"{{role}}"}""").GetAsync();

		result.Error.Code.Should().Be(AccountErrors.Server().Code);
	}

	/// <summary>
	/// Verifies that each refusal keeps a code the app can tell apart.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <param name="body">The body of the answer.</param>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(HttpStatusCode.NotFound, """{"type":"CarShare.CodeInvalid"}""", CarShareFailures.CodeInvalid)]
	[InlineData(HttpStatusCode.Conflict, """{"type":"CarShare.CarStillSaved"}""", CarShareFailures.CarStillSaved)]
	[InlineData(HttpStatusCode.BadRequest, "{}", CarShareFailures.CodeInvalid)]
	[InlineData(HttpStatusCode.TooManyRequests, "", CarShareFailures.TooManyRequests)]
	[InlineData(HttpStatusCode.ServiceUnavailable, "", CarShareFailures.Unavailable)]
	[InlineData(HttpStatusCode.Unauthorized, "", AccountErrors.NotSignedInCode)]
	[InlineData(HttpStatusCode.NotFound, "no problem body", "Account.Server")]
	public async Task JoinAsync_Refused_ShouldKeepTheReason(HttpStatusCode status, string body, string code)
	{
		var result = await Client(status, body).JoinAsync("ABCD-EFGH");

		result.Error.Code.Should().Be(string.Equals(code, "Account.Server", StringComparison.Ordinal) ? AccountErrors.Server().Code : code);
	}

	/// <summary>
	/// Verifies that the code travels in the body and never in the address.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task JoinAsync_Code_ShouldNotBeInTheAddress()
	{
		var handler = StubHttpMessageHandler.Always(HttpStatusCode.OK, """{"role":"Member","shareKey":"k1"}""");

		_ = await new CarShareClient(new HttpClient(handler) { BaseAddress = new Uri("https://parking.test/") }).JoinAsync("ABCD-EFGH");

		handler.Requests.Should().ContainSingle().Which.Should().Be("POST https://parking.test/api/v1/me/car-share/join");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a client whose server always gives one answer.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="body">The body.</param>
	/// <returns>The client.</returns>
	private static CarShareClient Client(HttpStatusCode status, string body)
	{
		return new CarShareClient(new HttpClient(StubHttpMessageHandler.Always(status, body)) { BaseAddress = new Uri("https://parking.test/") });
	}
	#endregion
}
