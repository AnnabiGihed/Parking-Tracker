using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Infrastructure.Features.Accounts;
using ParkingTracker.Infrastructure.Features.Availability;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilityEventClient"/>: the request carries the kind, the segment and the app version, only
///              an answer of 202 is accepted, and only a failure before the request left the phone counts as not reached, so that a timeout
///              or any answer is never sent again.
/// </summary>
public sealed class AvailabilityEventClientTests
{
	#region PostEventAsync Tests
	/// <summary>
	/// Verifies that the request is a post of the kind and the segment with the version header, and that 202 is accepted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_Accepted_ShouldSendKindSegmentAndVersion()
	{
		string? body = null;
		string? version = null;
		var client = Build(async (request, token) =>
		{
			body = await request.Content!.ReadAsStringAsync(token).ConfigureAwait(false);
			version = request.Headers.GetValues(AvailabilityEventClient.AppVersionHeader).Single();
			return new HttpResponseMessage(HttpStatusCode.Accepted);
		});

		var outcome = await client.PostEventAsync(ContributionKind.Left, "0123456789abcdef");

		outcome.Should().Be(AvailabilityPostOutcome.Accepted);
		using var parsed = JsonDocument.Parse(body!);
		parsed.RootElement.EnumerateObject().Select(property => $"{property.Name}={property.Value.GetString()}").Should().BeEquivalentTo("kind=Left", "segment=0123456789abcdef");
		version.Should().Be("1.2.0");
	}

	/// <summary>
	/// Verifies that any other answer, a refusal or an outage of the server, is delivered and is not to be sent again.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task PostEvent_OtherAnswer_ShouldNotBeDelivered(HttpStatusCode status)
	{
		var client = Build((_, _) => Task.FromResult(new HttpResponseMessage(status)));

		(await client.PostEventAsync(ContributionKind.Parked, "k")).Should().Be(AvailabilityPostOutcome.NotDelivered);
	}

	/// <summary>
	/// Verifies that a failure to connect, before the request left the phone, is reported as not reached.
	/// </summary>
	/// <param name="error">The kind of failure.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpRequestError.NameResolutionError)]
	[InlineData(HttpRequestError.SecureConnectionError)]
	public async Task PostEvent_ConnectionFailure_ShouldNotHaveReachedTheServer(HttpRequestError error)
	{
		var client = Build((_, _) => throw new HttpRequestException(error, "No route", new SocketException()));

		(await client.PostEventAsync(ContributionKind.Parked, "k")).Should().Be(AvailabilityPostOutcome.NotReached);
	}

	/// <summary>
	/// Verifies that a connection that ends after the request was sent is not sent again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_FailureAfterSending_ShouldNotBeDelivered()
	{
		var client = Build((_, _) => throw new HttpRequestException(HttpRequestError.ResponseEnded, "Closed"));

		(await client.PostEventAsync(ContributionKind.Parked, "k")).Should().Be(AvailabilityPostOutcome.NotDelivered);
	}

	/// <summary>
	/// Verifies that a time limit of the client is not sent again, because the server may have the event.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_TimeLimit_ShouldNotBeDelivered()
	{
		var client = Build((_, _) => throw new TaskCanceledException("Timed out"));

		(await client.PostEventAsync(ContributionKind.Parked, "k")).Should().Be(AvailabilityPostOutcome.NotDelivered);
	}

	/// <summary>
	/// Verifies that a reset or an abort of the connection after the request was sent is not sent again, while a refused connection is.
	/// </summary>
	/// <param name="socketError">The socket error under the connection failure.</param>
	/// <param name="expected">The outcome.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(SocketError.ConnectionReset, AvailabilityPostOutcome.NotDelivered)]
	[InlineData(SocketError.ConnectionAborted, AvailabilityPostOutcome.NotDelivered)]
	[InlineData(SocketError.TimedOut, AvailabilityPostOutcome.NotDelivered)]
	[InlineData(SocketError.ConnectionRefused, AvailabilityPostOutcome.NotReached)]
	[InlineData(SocketError.HostUnreachable, AvailabilityPostOutcome.NotReached)]
	[InlineData(SocketError.NetworkUnreachable, AvailabilityPostOutcome.NotReached)]
	[InlineData(SocketError.HostNotFound, AvailabilityPostOutcome.NotReached)]
	public async Task PostEvent_ConnectionErrorOfASocket_ShouldBeNotReachedOnlyInTheConnectPhase(SocketError socketError, AvailabilityPostOutcome expected)
	{
		var client = Build((_, _) => throw new HttpRequestException(HttpRequestError.ConnectionError, "Connection", new SocketException((int)socketError)));

		(await client.PostEventAsync(ContributionKind.Parked, "k")).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a connection error without a socket error under it is not sent again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_ConnectionErrorWithoutASocket_ShouldNotBeDelivered()
	{
		var client = Build((_, _) => throw new HttpRequestException(HttpRequestError.ConnectionError, "Connection"));

		(await client.PostEventAsync(ContributionKind.Parked, "k")).Should().Be(AvailabilityPostOutcome.NotDelivered);
	}

	/// <summary>
	/// Verifies that a failed sign-in refresh for another reason than the network is not sent again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_RefreshFailsForAnotherReason_ShouldNotBeDelivered()
	{
		var client = Build((_, _) => throw new TokenRefreshException(AccountErrors.NotSignedIn()));

		(await client.PostEventAsync(ContributionKind.Parked, "k")).Should().Be(AvailabilityPostOutcome.NotDelivered);
	}

	/// <summary>
	/// Verifies that a sign-in that failed because the network is down counts as not reached, so the event may be sent again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_RefreshFailsOffline_ShouldNotHaveReachedTheServer()
	{
		var offline = Build((_, _) => throw new TokenRefreshException(AccountErrors.Network()));

		(await offline.PostEventAsync(ContributionKind.Parked, "k")).Should().Be(AvailabilityPostOutcome.NotReached);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the client over a stub server.
	/// </summary>
	/// <param name="respond">What the stub server does with a request.</param>
	/// <returns>The client.</returns>
	private static AvailabilityEventClient Build(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
	{
		var stub = new StubHttpMessageHandler(respond);
		var factory = Substitute.For<IHttpClientFactory>();
		factory.CreateClient(AvailabilityEventClient.ClientName).Returns(_ => new HttpClient(stub, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test/") });
		return new AvailabilityEventClient(factory, new FixedAppVersion());
	}
	#endregion
}
