using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Stands in for the ports of the account handlers that only the API host implements (the token issuer, the admin session policy, the account
///              resource cipher, the subject hasher and the Google sign-in verifier). The use-case assembly registers those handlers for every host, so the container
///              check at build time needs a registration for each port; the jobs host never calls them, and a call fails loudly.
/// </summary>
internal static class ApiOnlyPortGuard
{
	#region Constants
	/// <summary>
	/// The message of the exception every stand-in throws.
	/// </summary>
	private const string Message = "This port is implemented by the API host only; the jobs host must not use it."; // not-user-text: diagnostic of the jobs host, logged and never shown
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the stand-ins for the ports that the API host implements.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The same collection.</returns>
	internal static IServiceCollection AddApiOnlyPortGuards(this IServiceCollection services)
	{
		_ = services.AddSingleton<IAccessTokenIssuer, UnavailableAccessTokenIssuer>();
		_ = services.AddSingleton<IAdminSessionPolicy, UnavailableAdminSessionPolicy>();
		_ = services.AddSingleton<IAccountResourceCipher, UnavailableAccountResourceCipher>();
		_ = services.AddSingleton<IGoogleSignInVerifier, UnavailableGoogleSignInVerifier>();
		_ = services.AddSingleton<ISubjectHasher, UnavailableSubjectHasher>();
		return services;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Stand-in for <see cref="IAccessTokenIssuer"/>.
	/// </summary>
	private sealed class UnavailableAccessTokenIssuer : IAccessTokenIssuer
	{
		#region IAccessTokenIssuer Implementation
		/// <inheritdoc />
		public IssuedAccessToken Issue(UserAccountId accountId, Guid familyId, bool adminSession, DateTimeOffset now)
		{
			throw new InvalidOperationException(Message);
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Stand-in for <see cref="IAdminSessionPolicy"/>.
	/// </summary>
	private sealed class UnavailableAdminSessionPolicy : IAdminSessionPolicy
	{
		#region IAdminSessionPolicy Implementation
		/// <inheritdoc />
		public bool IsAdminSession(SubjectHash subjectHash, string audience)
		{
			throw new InvalidOperationException(Message);
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Stand-in for <see cref="IAccountResourceCipher"/>.
	/// </summary>
	private sealed class UnavailableAccountResourceCipher : IAccountResourceCipher
	{
		#region IAccountResourceCipher Implementation
		/// <inheritdoc />
		public EncryptedProfile Encrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, ReadOnlySpan<byte> plaintext)
		{
			throw new InvalidOperationException(Message);
		}

		/// <inheritdoc />
		public Result<byte[]> Decrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, EncryptedProfile encrypted)
		{
			throw new InvalidOperationException(Message);
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Stand-in for <see cref="ISubjectHasher"/>.
	/// </summary>
	private sealed class UnavailableSubjectHasher : ISubjectHasher
	{
		#region ISubjectHasher Implementation
		/// <inheritdoc />
		public string Hash(string subject)
		{
			throw new InvalidOperationException(Message);
		}
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Stand-in for <see cref="IGoogleSignInVerifier"/>.
	/// </summary>
	private sealed class UnavailableGoogleSignInVerifier : IGoogleSignInVerifier
	{
		#region IGoogleSignInVerifier Implementation
		/// <inheritdoc />
		public Task<Result<IssuedSignInChallenge>> CreateChallengeAsync(CancellationToken cancellationToken = default)
		{
			throw new InvalidOperationException(Message);
		}

		/// <inheritdoc />
		public Task<Result<GoogleIdentity>> VerifyAsync(string idToken, CancellationToken cancellationToken = default)
		{
			throw new InvalidOperationException(Message);
		}
		#endregion
	}
	#endregion
}
