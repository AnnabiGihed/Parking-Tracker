using Microsoft.AspNetCore.Http;
using ParkingTracker.ApiService.Features.ConditionalRequests;

namespace ParkingTracker.Api.E2E.Tests.Features.ConditionalRequests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the 304 decision the reads of the API share: which <c>If-None-Match</c> values match, and that a header
///              the contract does not document an error for gets the full answer.
/// </summary>
public sealed class ConditionalReadTests
{
	#region Constants
	/// <summary>
	/// The entity tag of the current representation, in the form the data endpoints send it.
	/// </summary>
	private const string CurrentTag = "\"3f9a-fr\"";
	#endregion

	#region Matching Tests
	/// <summary>
	/// Verifies that a strong tag, a weak tag, a list with the tag and a star answer 304.
	/// </summary>
	/// <param name="header">The value of <c>If-None-Match</c>.</param>
	[Theory]
	[InlineData("\"3f9a-fr\"")]
	[InlineData("W/\"3f9a-fr\"")]
	[InlineData("\"other\", \"3f9a-fr\"")]
	[InlineData("*")]
	public void IsNotModified_HeaderNamesTheCurrentTag_ShouldBeTrue(string header)
	{
		var request = Get();
		request.Headers.IfNoneMatch = header;

		request.IsNotModified(CurrentTag).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that no header, another tag and a malformed tag get the full answer.
	/// </summary>
	/// <param name="header">The value of <c>If-None-Match</c>; <see langword="null"/> for none.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("\"other\"")]
	[InlineData("\"3f9a-nl\"")]
	[InlineData("3f9a-fr")]
	[InlineData("\"3f9a-fr")]
	public void IsNotModified_HeaderDoesNotNameTheCurrentTag_ShouldBeFalse(string? header)
	{
		var request = Get();
		if (header is not null)
		{
			request.Headers.IfNoneMatch = header;
		}

		request.IsNotModified(CurrentTag).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an <c>If-Match</c> that names another representation gets the full answer, because a read documents no 412.
	/// </summary>
	[Fact]
	public void IsNotModified_IfMatchNamesAnotherTag_ShouldBeFalse()
	{
		var request = Get();
		request.Headers.IfMatch = "\"other\"";

		request.IsNotModified(CurrentTag).Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a GET request without headers.
	/// </summary>
	/// <returns>The request.</returns>
	private static HttpRequest Get()
	{
		var context = new DefaultHttpContext();
		context.Request.Method = HttpMethods.Get;
		return context.Request;
	}
	#endregion
}
