using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Stands in for Google in the host tests: a discovery document with one signing key, and a token endpoint (as the message
///              handler of the OpenID Connect back channel) that answers a code exchange with an ID token the test chose, signed with
///              that key. The authorize endpoint is the real address of Google, which the tests only read in a redirect and never call.
/// </summary>
public sealed class FakeGoogle : HttpMessageHandler
{
	#region Constants
	/// <summary>
	/// The issuer of the ID tokens.
	/// </summary>
	public const string Issuer = "https://accounts.google.com";
	#endregion

	#region Fields
	/// <summary>
	/// The key that signs the ID tokens.
	/// </summary>
	private readonly RSA rsa = RSA.Create(2048);

	/// <summary>
	/// The key as the discovery document lists it.
	/// </summary>
	private readonly RsaSecurityKey key;
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the ID token the token endpoint returns next.
	/// </summary>
	public string? NextIdToken { get; set; }

	/// <summary>
	/// Gets the number of requests the token endpoint answered.
	/// </summary>
	public int TokenRequests { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FakeGoogle"/> class.
	/// </summary>
	public FakeGoogle()
	{
		key = new RsaSecurityKey(rsa) { KeyId = "test-key" };
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the discovery document the handler uses instead of the one at Google.
	/// </summary>
	/// <returns>The configuration with the authorize and token endpoints and the signing key.</returns>
	public OpenIdConnectConfiguration CreateConfiguration()
	{
		var configuration = new OpenIdConnectConfiguration
		{
			Issuer = Issuer,
			AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth",
			TokenEndpoint = "https://oauth2.googleapis.com/token",
		};
		configuration.SigningKeys.Add(key);
		return configuration;
	}

	/// <summary>
	/// Signs an ID token as Google would for the admin web client.
	/// </summary>
	/// <param name="clientId">The audience: the client ID of the admin web client.</param>
	/// <param name="subject">The Google subject.</param>
	/// <param name="emailVerified">The <c>email_verified</c> claim.</param>
	/// <param name="nonce">The nonce of the authorize request, or <see langword="null"/> for a token without one.</param>
	/// <returns>The compact ID token.</returns>
	public string IssueIdToken(string clientId, string subject, bool emailVerified, string? nonce)
	{
		var claims = new Dictionary<string, object>(StringComparer.Ordinal)
		{
			["sub"] = subject,
			["email"] = "admin@example.test",
			["email_verified"] = emailVerified,
		};
		if (nonce is not null)
		{
			claims["nonce"] = nonce;
		}

		return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
		{
			Issuer = Issuer,
			Audience = clientId,
			Claims = claims,
			Expires = DateTime.UtcNow.AddMinutes(30),
			SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
		});
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		TokenRequests++;
		var body = $"{{\"id_token\":\"{NextIdToken}\",\"access_token\":\"google-access-token\",\"token_type\":\"Bearer\",\"expires_in\":3600}}";
		return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
	}

	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			rsa.Dispose();
		}

		base.Dispose(disposing);
	}
	#endregion
}
