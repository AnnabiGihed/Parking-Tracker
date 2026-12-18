using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace ParkingTracker.AdminWeb.Features.Authentication.Oidc;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The protocol validator of the Google sign-in, without the handler's own nonce check. The nonce of the sign-in is issued by
///              the API (POST sessions/challenges), sent to Google by <see cref="AdminOidcEvents"/> and checked by the API when the ID
///              token is exchanged (POST sessions); its store is server-side and a nonce works once. The stock validator, even with
///              <c>RequireNonce</c> off, throws when the ID token carries a nonce it did not issue itself (the handler would have
///              kept it in a cookie), so the check is switched off here, in the one place the library provides for it. The state, the
///              PKCE verifier, the issuer, the audience, the signature and the lifetime of the ID token are still checked.
/// </summary>
public sealed class ApiNonceProtocolValidator : OpenIdConnectProtocolValidator
{
	#region Protected Methods
	/// <inheritdoc />
	protected override void ValidateNonce(OpenIdConnectProtocolValidationContext validationContext)
	{
		// The API validates the nonce when it receives the ID token; see the purpose of this type.
	}
	#endregion
}
