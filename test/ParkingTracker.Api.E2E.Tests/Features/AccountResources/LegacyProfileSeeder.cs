using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Api.E2E.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Seeds the profile row that the previous release left in <c>account_profiles</c> (ADR-0043), for the tests of the move into the
///              account resources. <c>PUT /me/profile</c> is gone, so the row is written the way that route did: the document is
///              encrypted with the cipher of the running API under the first revision and stored with the account's identifier.
/// </summary>
internal static class LegacyProfileSeeder
{
	#region Public Methods
	/// <summary>
	/// Stores a profile document, encrypted, as the profile of the signed-in account.
	/// </summary>
	/// <param name="harness">The harness with the running API and its database.</param>
	/// <param name="accessToken">The access token of the account.</param>
	/// <param name="document">The profile document.</param>
	/// <returns>A task that completes when the row is saved.</returns>
	public static async Task SeedAsync(SignInHarness harness, string accessToken, ProfileDocument document)
	{
		ArgumentNullException.ThrowIfNull(harness);
		var me = await harness.GetMeAsync(accessToken).ConfigureAwait(false);
		var accountId = new UserAccountId((await me.Content.ReadFromJsonAsync<MeResponse>().ConfigureAwait(false))!.AccountId);
		var cipher = harness.Factory.Services.GetRequiredService<IProfileCipher>();
		var encrypted = cipher.Encrypt(accountId, AccountProfile.FirstRevision, document.SchemaVersion, ProfileDocumentJson.Serialize(document));
		var profile = AccountProfile.Create(accountId, document.SchemaVersion, encrypted, DateOnly.FromDateTime(DateTime.UtcNow)).Value;
		var context = harness.OpenContext();
		await using (context.ConfigureAwait(false))
		{
			_ = context.Set<AccountProfile>().Add(profile);
			_ = await context.SaveChangesAsync().ConfigureAwait(false);
		}
	}
	#endregion
}
