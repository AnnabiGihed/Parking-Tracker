using System.Globalization;
using System.Net;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="LanguageHeaderHandler"/> (ADR-0044): a request to the API carries the UI language of the app as
///              <c>Accept-Language</c>, and a request that already carries the header keeps it. The test sets the culture of its own thread only,
///              so that it does not disturb the tests that run beside it.
/// </summary>
public sealed class LanguageHeaderHandlerTests
{
	#region Test Infrastructure
	/// <summary>
	/// Sends a request through the handler and gives the headers the stub received.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>A task with the value of the <c>Accept-Language</c> header as the next handler saw it.</returns>
	private static async Task<string> SendAsync(HttpRequestMessage request)
	{
		var stub = StubHttpMessageHandler.Always(HttpStatusCode.OK, "{}");
		using var invoker = new HttpMessageInvoker(new LanguageHeaderHandler { InnerHandler = stub });

		using var response = await invoker.SendAsync(request, CancellationToken.None).ConfigureAwait(false);

		return string.Join(",", stub.LastHeaders!.AcceptLanguage);
	}
	#endregion

	#region Header Tests
	/// <summary>
	/// Verifies that the header carries the UI language of the thread that sends.
	/// </summary>
	/// <param name="code">The language code.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("nl")]
	[InlineData("fr")]
	[InlineData("en")]
	public async Task Send_ShouldCarryTheCurrentUiLanguage(string code)
	{
		var previous = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
			using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example.test/api/v1/me");

			(await SendAsync(request)).Should().Be(code);
		}
		finally
		{
			CultureInfo.CurrentUICulture = previous;
		}
	}

	/// <summary>
	/// Verifies that a header that was set before is not overwritten.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Send_HeaderAlreadySet_ShouldKeepIt()
	{
		var previous = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("nl");
			using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example.test/api/v1/me");
			request.Headers.AcceptLanguage.ParseAdd("fr");

			(await SendAsync(request)).Should().Be("fr");
		}
		finally
		{
			CultureInfo.CurrentUICulture = previous;
		}
	}
	#endregion
}
