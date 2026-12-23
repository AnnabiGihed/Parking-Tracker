using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the source of Google's signing keys (ADR-0051). They prove that Pivot reads the keys from the source
///              this API registers: when that source cannot answer, the sign-in is refused and not a server error, and a token
///              under an unknown key id asks the source to read the keys again. In both cases the nonce stays usable.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class GoogleKeySourceTests
{
	#region Constants
	/// <summary>
	/// The Google subject the tests sign in with.
	/// </summary>
	private const string Subject = "google-subject-1";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GoogleKeySourceTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public GoogleKeySourceTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Key Source Tests
	/// <summary>
	/// Verifies that a sign-in while the keys cannot be read is refused with its reason in the log, and that the same token signs in
	/// once the keys are back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Exchange_KeysUnavailable_ShouldBeRefusedAndLeaveTheNonceUsable()
	{
		var keys = new SwitchableKeySource();
		await using var harness = await SignInHarness.StartAsync(server, configureServices: services => services.AddSingleton<IConfigurationManager<OpenIdConnectConfiguration>>(keys));
		var token = harness.Issuer.CreateIdToken(Subject, await harness.NewNonceAsync());

		var refused = await harness.ExchangeAsync(token);
		keys.Configuration = harness.Issuer.CreateConfiguration();
		var accepted = await harness.ExchangeAsync(token);

		refused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		string.Join('\n', harness.Factory.Log.Lines).Should().Contain("Google.TokenRefused.KeysUnavailable");
		accepted.StatusCode.Should().Be(HttpStatusCode.OK, "a sign-in that never got its keys must not burn the nonce");
	}

	/// <summary>
	/// Verifies that a token signed with a key the source does not hold yet is refused and asks the source to read the keys again, as
	/// after a rotation at Google, and that the same token signs in once the source has them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Exchange_UnknownKey_ShouldRequestARefreshAndLeaveTheNonceUsable()
	{
		var keys = new SwitchableKeySource { Configuration = new OpenIdConnectConfiguration { Issuer = TestGoogleIssuer.Issuer } };
		await using var harness = await SignInHarness.StartAsync(server, configureServices: services => services.AddSingleton<IConfigurationManager<OpenIdConnectConfiguration>>(keys));
		var token = harness.Issuer.CreateIdToken(Subject, await harness.NewNonceAsync());

		var refused = await harness.ExchangeAsync(token);
		var refreshes = keys.Refreshes;
		keys.Configuration = harness.Issuer.CreateConfiguration();
		var accepted = await harness.ExchangeAsync(token);

		refused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		refreshes.Should().BeGreaterThan(0);
		accepted.StatusCode.Should().Be(HttpStatusCode.OK);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A key source whose keys a test can change while the API runs; without keys it fails, as when Google is unreachable.
	/// </summary>
	private sealed class SwitchableKeySource : IConfigurationManager<OpenIdConnectConfiguration>
	{
		#region Properties
		/// <summary>
		/// Gets or sets the keys; <see langword="null"/> makes every read fail.
		/// </summary>
		public OpenIdConnectConfiguration? Configuration { get; set; }

		/// <summary>
		/// Gets the number of requests to read the keys again.
		/// </summary>
		public int Refreshes { get; private set; }
		#endregion

		#region IConfigurationManager Implementation
		/// <inheritdoc />
		public Task<OpenIdConnectConfiguration> GetConfigurationAsync(CancellationToken cancel)
		{
			return Task.FromResult(Configuration ?? throw new InvalidOperationException("Google cannot be reached."));
		}

		/// <inheritdoc />
		public void RequestRefresh()
		{
			Refreshes++;
		}
		#endregion
	}
	#endregion
}
