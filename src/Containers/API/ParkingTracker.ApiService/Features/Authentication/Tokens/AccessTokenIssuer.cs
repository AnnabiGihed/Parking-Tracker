using System.Globalization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;

namespace ParkingTracker.ApiService.Features.Authentication.Tokens;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Issues the access tokens of the API (ADR-0014): a JWT signed with ES256 under the current key, whose header carries
///              the key id, with the configured issuer, the audience <see cref="TokenOptions.Audience"/>, the account identifier
///              as <c>sub</c>, the family of the device session as <c>sid</c> (so a sign-out knows which device the caller holds) and a lifetime
///              of 15 minutes. The token carries <c>role</c> = <c>admin</c> only when the device session is an admin session (ADR-0038): the
///              subject was on the allow-list and the ID token was issued to an admin client at sign-in. The flag is stored with the family
///              and kept by every refresh, so a phone session never gets the role; the admin policy still checks the allow-list on each request.
/// </summary>
public sealed class AccessTokenIssuer : IAccessTokenIssuer
{
	#region Constants
	/// <summary>
	/// The minutes an access token lives.
	/// </summary>
	public const int LifetimeMinutes = 15;

	/// <summary>
	/// The name of the claim that carries the family of the device session the token was issued for.
	/// </summary>
	public const string SessionClaim = "sid";

	/// <summary>
	/// The name of the claim that carries the role of the account.
	/// </summary>
	public const string RoleClaim = "role";

	/// <summary>
	/// The value of the role claim of an admin.
	/// </summary>
	public const string AdminRole = "admin";
	#endregion

	#region Fields
	/// <summary>
	/// The signing keys.
	/// </summary>
	private readonly SigningKeyRing keys;

	/// <summary>
	/// The settings of the tokens.
	/// </summary>
	private readonly TokenOptions options;

	/// <summary>
	/// Writes and signs the tokens.
	/// </summary>
	private readonly JsonWebTokenHandler handler = new();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccessTokenIssuer"/> class.
	/// </summary>
	/// <param name="keys">The signing keys.</param>
	/// <param name="options">The settings of the tokens.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AccessTokenIssuer(SigningKeyRing keys, IOptions<TokenOptions> options)
	{
		ArgumentNullException.ThrowIfNull(keys);
		ArgumentNullException.ThrowIfNull(options);
		this.keys = keys;
		this.options = options.Value;
	}
	#endregion

	#region IAccessTokenIssuer Implementation
	/// <inheritdoc />
	public IssuedAccessToken Issue(UserAccountId accountId, Guid familyId, bool adminSession, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		var issuedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
		var expiresAt = issuedAt.AddMinutes(LifetimeMinutes);
		var claims = new Dictionary<string, object>(StringComparer.Ordinal)
		{
			[JwtRegisteredClaimNames.Sub] = accountId.Value.ToString("D", CultureInfo.InvariantCulture),
			[SessionClaim] = familyId.ToString("D", CultureInfo.InvariantCulture),
		};
		if (adminSession)
		{
			claims[RoleClaim] = AdminRole;
		}

		var descriptor = new SecurityTokenDescriptor
		{
			Issuer = options.Issuer,
			Audience = TokenOptions.Audience,
			IssuedAt = issuedAt.UtcDateTime,
			NotBefore = issuedAt.UtcDateTime,
			Expires = expiresAt.UtcDateTime,
			Claims = claims,
			SigningCredentials = new SigningCredentials(keys.Current, SecurityAlgorithms.EcdsaSha256),
		};
		return new IssuedAccessToken(handler.CreateToken(descriptor), expiresAt);
	}
	#endregion
}
