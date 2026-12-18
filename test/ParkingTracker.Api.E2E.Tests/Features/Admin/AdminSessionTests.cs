using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.ApiService.Features.Authentication.Tokens;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the admin session rule (ADR-0038) on a real database: an allow-listed account that signs in with
///              the phone's client gets no admin role and the admin endpoints answer 403; with the admin client it gets the role and
///              they answer 200; a refresh keeps the role of the session it renews, in the token and in the stored flag; an account
///              that is not on the allow-list gets no role from the admin client either.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AdminSessionTests
{
	#region Constants
	/// <summary>
	/// The Google subject on the allow-list.
	/// </summary>
	private const string AdminSubject = "google-admin-1";

	/// <summary>
	/// The Google subject of a driver, who is not on the allow-list.
	/// </summary>
	private const string DriverSubject = "google-driver-1";

	/// <summary>
	/// The route of the admin area list.
	/// </summary>
	private const string AreasRoute = "/api/v1/admin/areas";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminSessionTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AdminSessionTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Sign-In Tests
	/// <summary>
	/// Verifies that an allow-listed account that signs in through the phone's client gets no admin role, and that the admin
	/// endpoints refuse its token.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_AllowListedAccountOnThePhoneClient_ShouldGetNoRoleAndBe403OnTheAdminEndpoints()
	{
		await using var harness = await StartAsync();

		var tokens = await harness.SignInAsync(AdminSubject);

		HasAdminRole(tokens.AccessToken).Should().BeFalse();
		(await GetAreasAsync(harness, tokens.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await ReadFlagsAsync(harness)).Should().ContainSingle().Which.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an allow-listed account that signs in through the admin client gets the admin role and reaches the admin
	/// endpoints.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_AllowListedAccountOnTheAdminClient_ShouldGetTheRoleAndBe200OnTheAdminEndpoints()
	{
		await using var harness = await StartAsync();

		var tokens = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		HasAdminRole(tokens.AccessToken).Should().BeTrue();
		(await GetAreasAsync(harness, tokens.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);
		(await ReadFlagsAsync(harness)).Should().ContainSingle().Which.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an account that is not on the allow-list gets no role from the admin client, and is refused by the admin
	/// endpoints.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_AccountNotOnTheAllowListOnTheAdminClient_ShouldGetNoRole()
	{
		await using var harness = await StartAsync();

		var tokens = await harness.SignInAsync(DriverSubject, TestGoogleIssuer.AdminAudience);

		HasAdminRole(tokens.AccessToken).Should().BeFalse();
		(await GetAreasAsync(harness, tokens.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
	}
	#endregion

	#region Refresh Tests
	/// <summary>
	/// Verifies that a refresh keeps the role of an admin session, twice in a row, and that a refresh of a phone session never
	/// gains it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_AdminAndPhoneSessions_ShouldKeepWhatTheSessionHad()
	{
		await using var harness = await StartAsync();
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);
		var phone = await harness.SignInAsync(AdminSubject);

		var adminAgain = await harness.RefreshSucceedingAsync(admin.RefreshToken);
		var adminThird = await harness.RefreshSucceedingAsync(adminAgain.RefreshToken);
		var phoneAgain = await harness.RefreshSucceedingAsync(phone.RefreshToken);

		HasAdminRole(adminAgain.AccessToken).Should().BeTrue();
		HasAdminRole(adminThird.AccessToken).Should().BeTrue();
		HasAdminRole(phoneAgain.AccessToken).Should().BeFalse();
		(await GetAreasAsync(harness, adminThird.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);
		(await GetAreasAsync(harness, phoneAgain.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the host with the admin subject on the allow-list.
	/// </summary>
	/// <returns>The harness.</returns>
	private Task<SignInHarness> StartAsync()
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal) { ["Admin:Subjects"] = AdminSubject };
		return SignInHarness.StartAsync(server, settings: settings);
	}

	/// <summary>
	/// Tells whether an access token carries the admin role.
	/// </summary>
	/// <param name="accessToken">The access token.</param>
	/// <returns><see langword="true"/> when the <c>role</c> claim is <c>admin</c>.</returns>
	private static bool HasAdminRole(string accessToken)
	{
		var token = new JsonWebTokenHandler().ReadJsonWebToken(accessToken);
		return token.TryGetClaim(AccessTokenIssuer.RoleClaim, out var role) && string.Equals(role.Value, AccessTokenIssuer.AdminRole, StringComparison.Ordinal);
	}

	/// <summary>
	/// Calls the admin area list with an access token.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <returns>The answer.</returns>
	private static async Task<HttpResponseMessage> GetAreasAsync(SignInHarness harness, string accessToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, AreasRoute);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		return await harness.Client.SendAsync(request).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the stored admin flag of every session that has not been rotated, which is the live token of each family.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The flags.</returns>
	private static async Task<List<bool>> ReadFlagsAsync(SignInHarness harness)
	{
		var context = harness.OpenContext();
		await using (context.ConfigureAwait(false))
		{
			return await context.Set<DeviceSession>().Where(session => session.RotatedOn == null).Select(session => session.AdminSession).ToListAsync().ConfigureAwait(false);
		}
	}
	#endregion
}
