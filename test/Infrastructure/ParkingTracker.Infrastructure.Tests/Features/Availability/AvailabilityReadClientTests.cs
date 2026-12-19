using System.Net;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.Features.Availability;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilityReadClient"/>: the answer is read once and kept for its lifetime, then asked again with
///              the entity tag so that a 304 renews it, and a failed read is a failure of its own kind.
/// </summary>
public sealed class AvailabilityReadClientTests
{
	#region Constants
	/// <summary>
	/// A body with one available segment in one area.
	/// </summary>
	private const string Body = """{"asOf":"2026-12-19T10:00:00+00:00","enabledAreas":["ixelles"],"available":["k1"]}""";
	#endregion

	#region Static Instances
	/// <summary>
	/// The box the tests read.
	/// </summary>
	private static readonly GeoBox Box = GeoBox.Around(new GeoPoint(50.8265, 4.3650), 0.002);
	#endregion

	#region ReadAsync Tests
	/// <summary>
	/// Verifies that an answer is parsed with the lifetime of the server, and that a second read inside it makes no request.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_WithinLifetime_ShouldServeTheRememberedAnswerWithoutARequest()
	{
		var server = new Server(_ => Answer(HttpStatusCode.OK, "\"v1\"", 60));
		var client = server.Client();

		var first = await client.ReadAsync(Box);
		server.Clock.Advance(TimeSpan.FromSeconds(20));
		var second = await client.ReadAsync(Box);

		first.Value.Available.Should().Equal("k1");
		first.Value.Lifetime.Should().Be(TimeSpan.FromSeconds(60));
		second.Value.Lifetime.Should().Be(TimeSpan.FromSeconds(40));
		server.Requests.Should().Be(1);
	}

	/// <summary>
	/// Verifies that after the lifetime the entity tag is sent and a 304 renews the remembered answer with a new lifetime.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_AfterLifetime_ShouldSendTheTagAndAcceptNotModified()
	{
		var server = new Server(request => request.Headers.IfNoneMatch.Count == 0 ? Answer(HttpStatusCode.OK, "\"v1\"", 60) : Answer(HttpStatusCode.NotModified, "\"v1\"", 60));
		var client = server.Client();

		await client.ReadAsync(Box);
		server.Clock.Advance(TimeSpan.FromSeconds(61));
		var renewed = await client.ReadAsync(Box);
		var cached = await client.ReadAsync(Box);

		renewed.IsSuccess.Should().BeTrue();
		renewed.Value.Available.Should().Equal("k1");
		cached.Value.Available.Should().Equal("k1");
		server.Requests.Should().Be(2);
		server.SentTag.Should().Be("\"v1\"");
	}

	/// <summary>
	/// Verifies that an error status, an unreachable server and a time limit are failures.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_ServerFails_ShouldGiveFailures()
	{
		var status = await new Server(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)).Client().ReadAsync(Box);
		var unreachable = await new Server(_ => throw new HttpRequestException("Down")).Client().ReadAsync(Box);
		var timedOut = await new Server(_ => throw new TaskCanceledException("Slow")).Client().ReadAsync(Box);

		status.Error.Message.Should().Contain("HTTP 500");
		unreachable.Error.Message.Should().Contain("unreachable");
		timedOut.Error.Message.Should().Contain("timed out");
	}

	/// <summary>
	/// Verifies that an answer that is not JSON is a failure of its own, never an empty answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_InvalidJson_ShouldFailAsAnUnexpectedAnswer()
	{
		var server = new Server(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, "not json"));

		var result = await server.Client().ReadAsync(Box);

		result.IsFailure.Should().BeTrue();
		result.Error.Message.Should().Contain("unexpected answer");
	}

	/// <summary>
	/// Verifies that lists that are missing in the answer are read as empty lists, which the layer shows as not enabled.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_NullLists_ShouldBeReadAsEmpty()
	{
		var server = new Server(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, """{"asOf":"2026-12-19T10:00:00+00:00","enabledAreas":null,"available":null}"""));

		var result = await server.Client().ReadAsync(Box);

		result.Value.EnabledAreas.Should().BeEmpty();
		result.Value.Available.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the memory is cleared when a ninth box arrives, so that panning cannot make it grow, and that a box that was cleared is
	/// then read again in full, without a tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_NinthBox_ShouldClearTheMemoryAndAskAgainWithoutTag()
	{
		var server = new Server(_ => Answer(HttpStatusCode.OK, "\"v1\"", 60));
		var client = server.Client();
		for (var index = 0; index < 8; index++)
		{
			await client.ReadAsync(GeoBox.Around(new GeoPoint(50.8 + (index * 0.01), 4.3), 0.002));
		}

		await client.ReadAsync(GeoBox.Around(new GeoPoint(51.5, 4.3), 0.002));
		var again = server.Requests;

		// Past the lifetime an entry that was kept would be asked again with its tag.
		server.Clock.Advance(TimeSpan.FromSeconds(61));
		await client.ReadAsync(GeoBox.Around(new GeoPoint(50.8, 4.3), 0.002));

		server.Requests.Should().Be(again + 1);
		server.SentTag.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a 304 for a box whose entry was cleared is a failure, not an empty answer: the phone has nothing to show for it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_NotModifiedWithoutAnEntry_ShouldFail()
	{
		var server = new Server(_ => Answer(HttpStatusCode.NotModified, "\"v1\"", 60));

		var result = await server.Client().ReadAsync(Box);

		result.IsFailure.Should().BeTrue();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the answer of the server.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="tag">The entity tag.</param>
	/// <param name="seconds">The lifetime.</param>
	/// <returns>The answer.</returns>
	private static HttpResponseMessage Answer(HttpStatusCode status, string tag, int seconds)
	{
		var response = status == HttpStatusCode.NotModified ? new HttpResponseMessage(status) : StubHttpMessageHandler.Text(status, Body);
		response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(tag);
		response.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { Private = true, MaxAge = TimeSpan.FromSeconds(seconds) };
		return response;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A stub server that counts the requests and remembers the entity tag of the last one.
	/// </summary>
	private sealed class Server
	{
		#region Fields
		/// <summary>
		/// What the server answers to a request.
		/// </summary>
		private readonly Func<HttpRequestMessage, HttpResponseMessage> answer;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Server"/> class.
		/// </summary>
		/// <param name="answer">What the server answers to a request.</param>
		public Server(Func<HttpRequestMessage, HttpResponseMessage> answer)
		{
			this.answer = answer;
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the fake clock of the client.
		/// </summary>
		public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

		/// <summary>
		/// Gets how many requests the server received.
		/// </summary>
		public int Requests { get; private set; }

		/// <summary>
		/// Gets the entity tag of the last request, or <see langword="null"/>.
		/// </summary>
		public string? SentTag { get; private set; }
		#endregion

		#region Public Methods
		/// <summary>
		/// Builds the client over this server.
		/// </summary>
		/// <returns>The client.</returns>
		public AvailabilityReadClient Client()
		{
			var stub = new StubHttpMessageHandler((request, _) =>
			{
				Requests++;
				SentTag = request.Headers.IfNoneMatch.FirstOrDefault()?.ToString() ?? SentTag;
				return Task.FromResult(answer(request));
			});
			var factory = Substitute.For<IHttpClientFactory>();
			factory.CreateClient(AvailabilityEventClient.ClientName).Returns(_ => new HttpClient(stub, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test/") });
			return new AvailabilityReadClient(factory, Clock);
		}
		#endregion
	}
	#endregion
}
