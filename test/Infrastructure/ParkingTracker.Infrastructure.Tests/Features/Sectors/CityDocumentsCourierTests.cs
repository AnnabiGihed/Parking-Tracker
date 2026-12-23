using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Infrastructure.Features.Sectors;
using ParkingTracker.Infrastructure.Tests.Features.Accounts.TestDoubles;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The courier of the City documents (ADR-0053), built as the app builds it: what it fetches and sends, what it refuses, that
///              the City never sees the sign-in, and the pause after a failure.
/// </summary>
public sealed class CityDocumentsCourierTests
{
	#region Constants
	/// <summary>
	/// A document whose address holds an encoded space.
	/// </summary>
	private const string First = "https://www.bruxelles.be/sites/default/files/bxl/A%20B.pdf";

	/// <summary>
	/// A second document.
	/// </summary>
	private const string Second = "https://www.bruxelles.be/sites/default/files/bxl/C.pdf";
	#endregion

	#region Fields
	/// <summary>
	/// The clock of the courier, which the tests move.
	/// </summary>
	private readonly MutableClock clock = new();

	/// <summary>
	/// The body the City answers with.
	/// </summary>
	private byte[] document = Encoding.ASCII.GetBytes("%PDF-1.7 list");

	/// <summary>
	/// The status the City answers with.
	/// </summary>
	private HttpStatusCode cityStatus = HttpStatusCode.OK;
	#endregion

	#region Delivery Tests
	/// <summary>
	/// Verifies that each document is fetched without the sign-in and sent with it, in order.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DeliverAsync_WithTwoAddresses_ShouldFetchWithoutTheTokenAndSendWithIt()
	{
		var city = City();
		var server = Server();
		using var provider = Build(city, server);

		await Courier(provider).DeliverAsync([First, Second]);

		city.Requests.Should().Equal($"GET {First}", $"GET {Second}");
		city.LastHeaders!.Authorization.Should().BeNull();
		server.Requests.Should().HaveCount(2);
		server.Requests[0].Should().EndWith("api/v1/city-documents?url=" + Uri.EscapeDataString(First));
		server.LastHeaders!.Authorization!.Parameter.Should().Be("access-1");
	}

	/// <summary>
	/// Verifies that an address outside the City's website over https is never fetched.
	/// </summary>
	/// <param name="address">The refused address.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("https://example.org/list.pdf")]
	[InlineData("http://www.bruxelles.be/list.pdf")]
	[InlineData("https://www.bruxelles.be:8443/list.pdf")]
	[InlineData("https://www.bruxelles.be.example.org/list.pdf")]
	[InlineData("not an address")]
	public async Task DeliverAsync_WithAForeignAddress_ShouldCallNobody(string address)
	{
		var city = City();
		var server = Server();
		using var provider = Build(city, server);

		await Courier(provider).DeliverAsync([address]);

		city.Requests.Should().BeEmpty();
		server.Requests.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a redirect, another error status, a page instead of a PDF and a document that is too large are not sent, and stop
	/// the delivery.
	/// </summary>
	/// <param name="status">The status of the City.</param>
	/// <param name="prefix">The start of the body.</param>
	/// <param name="length">The length of the body.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.Found, "%PDF-1.7", 20)]
	[InlineData(HttpStatusCode.NotFound, "%PDF-1.7", 20)]
	[InlineData(HttpStatusCode.OK, "<html>", 20)]
	[InlineData(HttpStatusCode.OK, "%PDF-1.7", (2 * 1024 * 1024) + 1)]
	public async Task DeliverAsync_WithABadAnswerOfTheCity_ShouldStopWithoutSending(HttpStatusCode status, string prefix, int length)
	{
		cityStatus = status;
		document = new byte[length];
		Encoding.ASCII.GetBytes(prefix).CopyTo(document, 0);
		var city = City();
		var server = Server();
		using var provider = Build(city, server);

		await Courier(provider).DeliverAsync([First, Second]);

		city.Requests.Should().ContainSingle();
		server.Requests.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that nothing is tried for 24 hours after a failure, and that the next attempt is made afterwards.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DeliverAsync_AfterAFailure_ShouldWaitADay()
	{
		var city = City();
		var server = Server(HttpStatusCode.Forbidden);
		using var provider = Build(city, server);
		var courier = Courier(provider);
		await courier.DeliverAsync([First, Second]);

		clock.Advance(TimeSpan.FromHours(23));
		await courier.DeliverAsync([First]);
		var withinTheDay = city.Requests.Count;
		clock.Advance(TimeSpan.FromHours(2));
		await courier.DeliverAsync([First]);

		withinTheDay.Should().Be(1);
		city.Requests.Should().HaveCount(2);
	}

	/// <summary>
	/// Verifies that the app gets one courier, so the pause and the single delivery hold for the whole app.
	/// </summary>
	[Fact]
	public void Install_ShouldRegisterOneCourier()
	{
		using var provider = Build(City(), Server());

		Courier(provider).Should().BeSameAs(Courier(provider)).And.BeOfType<CityDocumentsCourier>();
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Resolves the courier.
	/// </summary>
	/// <param name="provider">The services of the app.</param>
	/// <returns>The courier.</returns>
	private static ICityDocumentsCourier Courier(ServiceProvider provider) => provider.GetRequiredService<ICityDocumentsCourier>();

	/// <summary>
	/// Creates the stub of the City.
	/// </summary>
	/// <returns>The handler.</returns>
	private StubHttpMessageHandler City() => new((_, _) => Task.FromResult(new HttpResponseMessage(cityStatus) { Content = new ByteArrayContent(document) }));

	/// <summary>
	/// Creates the stub of our server.
	/// </summary>
	/// <param name="status">The status it answers with.</param>
	/// <returns>The handler.</returns>
	private static StubHttpMessageHandler Server(HttpStatusCode status = HttpStatusCode.NoContent) => StubHttpMessageHandler.Always(status, string.Empty);

	/// <summary>
	/// Builds the services as the app does, signed in, with both networks stubbed.
	/// </summary>
	/// <param name="city">The stub of the City.</param>
	/// <param name="server">The stub of our server.</param>
	/// <returns>The services.</returns>
	private ServiceProvider Build(StubHttpMessageHandler city, StubHttpMessageHandler server)
	{
		var store = new InMemorySessionTokenStore();
		store.Seed(new SessionTokens("access-1", clock.GetUtcNow().AddDays(30), "refresh-1"));
		var services = new ServiceCollection();
		_ = services.AddLogging();
		_ = services.AddSingleton<TimeProvider>(clock);
		_ = services.AddSingleton<ISessionTokenStore>(store);
		new InfrastructureServiceInstaller().Install(services, new ConfigurationBuilder().Build());
		_ = services.AddHttpClient(CityDocumentsCourier.CityClientName).ConfigurePrimaryHttpMessageHandler(() => city);
		_ = services.AddHttpClient(CityDocumentsCourier.ServerClientName).ConfigurePrimaryHttpMessageHandler(() => server);
		return services.BuildServiceProvider();
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A clock the test moves, so the pause after a failure needs no waiting.
	/// </summary>
	private sealed class MutableClock : TimeProvider
	{
		#region Fields
		/// <summary>
		/// The current moment.
		/// </summary>
		private DateTimeOffset now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
		#endregion

		#region Public Methods
		/// <inheritdoc />
		public override DateTimeOffset GetUtcNow() => now;

		/// <summary>
		/// Moves the clock.
		/// </summary>
		/// <param name="by">How far.</param>
		public void Advance(TimeSpan by) => now += by;
		#endregion
	}
	#endregion
}
