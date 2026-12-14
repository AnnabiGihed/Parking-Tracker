using System.Data.Common;
using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ParkingTracker.ApiService.Features.Authentication;
using ParkingTracker.ApiService.Features.Localization;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.Api.E2E.Tests.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="AccountLanguageCultureProvider"/> without a host or a database: a failed read of the stored
///              language gives no culture, so the request is answered in English instead of failing. They live here because this is
///              the only test project that references the API host.
/// </summary>
public sealed class AccountLanguageCultureProviderTests
{
	#region Failure Tests
	/// <summary>
	/// Verifies that a database fault while reading the stored language gives no culture instead of an exception.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DetermineProviderCultureResult_DatabaseFault_ShouldReturnNoCulture()
	{
		var context = SignedInContext(FailingRepository.Create(new FakeDbException()));

		var result = await new AccountLanguageCultureProvider().DetermineProviderCultureResult(context);

		result.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a cancelled request still ends with the cancellation, which is not a fault of the store.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DetermineProviderCultureResult_Cancelled_ShouldRethrow()
	{
		var context = SignedInContext(FailingRepository.Create(new OperationCanceledException()));

		var determine = () => new AccountLanguageCultureProvider().DetermineProviderCultureResult(context);

		await determine.Should().ThrowAsync<OperationCanceledException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a signed-in request whose services hold the given repository.
	/// </summary>
	/// <param name="repository">The preferences repository the provider reads.</param>
	/// <returns>The request context.</returns>
	private static DefaultHttpContext SignedInContext(IAccountPreferencesRepository repository)
	{
		var context = new DefaultHttpContext
		{
			User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "Bearer")),
		};
		var accessor = new HttpContextAccessor { HttpContext = context };
		context.RequestServices = new ServiceCollection()
			.AddSingleton<ICurrentUser>(new AccountCurrentUser(accessor))
			.AddSingleton(repository)
			.AddSingleton<ILogger<AccountLanguageCultureProvider>>(NullLogger<AccountLanguageCultureProvider>.Instance)
			.BuildServiceProvider();
		return context;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A database fault, as a database provider would throw it, without a database.
	/// </summary>
	private sealed class FakeDbException : DbException;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A preferences repository whose every call throws the given exception, so the test needs no database.
	/// </summary>
	public class FailingRepository : DispatchProxy
	{
		#region Fields
		/// <summary>
		/// The exception every call throws.
		/// </summary>
		private Exception problem = new InvalidOperationException();
		#endregion

		#region Factory Methods
		/// <summary>
		/// Creates a repository that throws <paramref name="problem"/> from every call.
		/// </summary>
		/// <param name="problem">The exception to throw.</param>
		/// <returns>The repository.</returns>
		public static IAccountPreferencesRepository Create(Exception problem)
		{
			var repository = Create<IAccountPreferencesRepository, FailingRepository>();
			((FailingRepository)(object)repository).problem = problem;
			return repository;
		}
		#endregion

		#region Protected Methods
		/// <inheritdoc />
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw problem;
		#endregion
	}
	#endregion
}
