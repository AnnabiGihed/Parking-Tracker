using System.Data.Common;
using Microsoft.AspNetCore.Localization;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.ApiService.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The culture of a signed-in request that carries no usable <c>Accept-Language</c> (ADR-0044, section 5): the language
///              stored with the account, read by one lookup on the primary key of <c>account_preferences</c>. An anonymous request,
///              an account without a stored language or an account that is gone gives no answer, so the next provider, and in the end
///              English, decides. It runs after authentication, which sets the user. The language only chooses the wording of error
///              answers, so a failed read is logged and gives no answer either: a database fault must not turn every signed-in
///              request into a 500, which a request that needs no data from the database would otherwise become.
/// </summary>
public sealed partial class AccountLanguageCultureProvider : RequestCultureProvider
{
	#region Public Methods
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="httpContext"/> is <see langword="null"/>.</exception>
	public override async Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
	{
		ArgumentNullException.ThrowIfNull(httpContext);
		var currentUser = httpContext.RequestServices.GetRequiredService<ICurrentUser>();
		if (currentUser.UserId is not { } accountId)
		{
			return null;
		}

		var preferences = httpContext.RequestServices.GetRequiredService<IAccountPreferencesRepository>();
		try
		{
			var stored = await preferences.FindByIdAsync(new UserAccountId(accountId), httpContext.RequestAborted).ConfigureAwait(false);
			return stored?.Language is null ? null : new ProviderCultureResult(stored.Language.Code);
		}
		catch (Exception problem) when (problem is DbException or InvalidOperationException or TimeoutException)
		{
			LogStoredLanguageUnread(httpContext.RequestServices.GetRequiredService<ILogger<AccountLanguageCultureProvider>>(), problem);
			return null;
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that the stored language could not be read, so the request is answered in English.
	/// </summary>
	/// <param name="logger">The logger of the provider.</param>
	/// <param name="problem">The failure of the read.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The stored language could not be read; the request is answered in English")]
	private static partial void LogStoredLanguageUnread(ILogger logger, Exception problem);
	#endregion
}
