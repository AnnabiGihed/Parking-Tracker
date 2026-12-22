using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Infrastructure.Features.VehicleCatalogue;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests that <see cref="ApiVehicleModels"/> reads the car models of a make from the API (ADR-0048), keeps them in memory for an
///              hour, never fails the form (an empty list for <c>other</c>, a refusal, a timeout or an answer that cannot be read, or the
///              copy in memory when there is one), does not repeat a failed call for a minute, and escapes the make code in the address.
/// </summary>
public sealed class ApiVehicleModelsTests
{
	#region Constants
	/// <summary>
	/// An answer with two models of Tesla, the second without dates.
	/// </summary>
	private const string Body = """
		{"models":[{"name":"MODEL Y","firstYear":2020,"lastYear":2026},{"name":"ROADSTER","firstYear":null,"lastYear":null}],"asOf":"2026-12-22T06:20:00+00:00"}
		""";
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds the client over a stub of the API.
	/// </summary>
	/// <param name="respond">Answers each request.</param>
	/// <param name="handler">The stub, to inspect the requests.</param>
	/// <param name="clock">The clock the client reads.</param>
	/// <returns>The client.</returns>
	private static ApiVehicleModels Create(Func<HttpRequestMessage, HttpResponseMessage> respond, out StubHttpMessageHandler handler, out FakeTimeProvider clock)
	{
		var stub = new StubHttpMessageHandler((request, _) => Task.FromResult(respond(request)));
		handler = stub;
		clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));
		var factory = Substitute.For<IHttpClientFactory>();
		factory.CreateClient(ApiVehicleModels.ClientName).Returns(_ => new HttpClient(stub, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test/") });
		return new ApiVehicleModels(factory, clock, NullLogger<ApiVehicleModels>.Instance);
	}
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that the models are read in the order of the answer, with their years, from the route of the make.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetModelsAsync_Ok_ShouldMapTheModelsInOrder()
	{
		var models = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, Body), out var handler, out _);

		var read = await models.GetModelsAsync("tesla");

		read.Select(model => (model.Name, model.FirstYear, model.LastYear)).Should().Equal(("MODEL Y", 2020, 2026), ("ROADSTER", null, null));
		handler.Requests.Should().Equal("GET https://api.example.test/api/v1/vehicle-catalogue/makes/tesla/models");
	}

	/// <summary>
	/// Verifies that a make code is escaped in the address, so it can never change the route.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetModelsAsync_CodeWithSlash_ShouldBeEscaped()
	{
		var models = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, Body), out var handler, out _);

		_ = await models.GetModelsAsync("a/b?c");

		handler.Requests.Should().Equal("GET https://api.example.test/api/v1/vehicle-catalogue/makes/a%2Fb%3Fc/models");
	}

	/// <summary>
	/// Verifies that "other", an empty code and a blank code are never asked: there is nothing to suggest.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("other")]
	[InlineData("")]
	[InlineData("  ")]
	public async Task GetModelsAsync_NoMakeOrOther_ShouldAnswerEmptyWithoutACall(string code)
	{
		var models = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, Body), out var handler, out _);

		var read = await models.GetModelsAsync(code);

		read.Should().BeEmpty();
		handler.Requests.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an empty list from the server is a good answer that is kept as well.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetModelsAsync_EmptyAnswer_ShouldBeKept()
	{
		var models = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, "{\"models\":[],\"asOf\":null}"), out var handler, out _);

		_ = await models.GetModelsAsync("lada");
		var again = await models.GetModelsAsync("lada");

		again.Should().BeEmpty();
		handler.Requests.Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that a model without a name is left out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetModelsAsync_ModelWithoutAName_ShouldBeSkipped()
	{
		var models = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, "{\"models\":[{\"name\":\" \",\"firstYear\":1,\"lastYear\":2},{\"name\":\"X\",\"firstYear\":null,\"lastYear\":null}]}"), out _, out _);

		var read = await models.GetModelsAsync("tesla");

		read.Select(model => model.Name).Should().Equal("X");
	}
	#endregion

	#region Memory Tests
	/// <summary>
	/// Verifies that the models of a make are kept for an hour, per make, and asked again after it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetModelsAsync_SameMake_ShouldBeKeptForAnHourThenAskedAgain()
	{
		var models = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, Body), out var handler, out var clock);

		_ = await models.GetModelsAsync("tesla");
		clock.Advance(ApiVehicleModels.KeepFor - TimeSpan.FromSeconds(1));
		_ = await models.GetModelsAsync("tesla");
		_ = await models.GetModelsAsync("dacia");
		clock.Advance(TimeSpan.FromSeconds(2));
		_ = await models.GetModelsAsync("tesla");

		handler.Requests.Select(request => request.Split('/')[^2]).Should().Equal("tesla", "dacia", "tesla");
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that an answer that is not a success leaves the list empty without an exception.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.NotModified)]
	public async Task GetModelsAsync_FailureStatus_ShouldAnswerEmpty(HttpStatusCode status)
	{
		var models = Create(_ => new HttpResponseMessage(status), out _, out _);

		var read = await models.GetModelsAsync("tesla");

		read.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a call that fails (offline, a timeout) or an answer that cannot be read leaves the list empty without an exception.
	/// </summary>
	/// <param name="body">The body, or <see langword="null"/> to fail the call itself.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("not json")]
	[InlineData("null")]
	[InlineData("{\"models\":null}")]
	[InlineData("{\"models\":[{\"name\":7}]}")]
	public async Task GetModelsAsync_UnusableAnswer_ShouldAnswerEmpty(string? body)
	{
		var models = Create(_ => body is null ? throw new HttpRequestException("offline") : StubHttpMessageHandler.Text(HttpStatusCode.OK, body), out _, out _);

		var read = await models.GetModelsAsync("tesla");

		read.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a call that failed is not repeated for a minute, so offline taps do not each wait for a timeout, and is made again after it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetModelsAsync_AfterAFailure_ShouldNotRepeatTheCallForAMinute()
	{
		var online = false;
		var models = Create(_ => online ? StubHttpMessageHandler.Text(HttpStatusCode.OK, Body) : throw new HttpRequestException("offline"), out var handler, out var clock);

		_ = await models.GetModelsAsync("tesla");
		_ = await models.GetModelsAsync("tesla");
		online = true;
		clock.Advance(ApiVehicleModels.RetryAfterFailure + TimeSpan.FromSeconds(1));
		var read = await models.GetModelsAsync("tesla");

		handler.Requests.Should().HaveCount(2);
		read.Should().HaveCount(2);
	}

	/// <summary>
	/// Verifies that a failure after an hour keeps answering the copy in memory instead of nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetModelsAsync_FailureAfterACopyWentOld_ShouldKeepAnsweringTheCopy()
	{
		var online = true;
		var models = Create(_ => online ? StubHttpMessageHandler.Text(HttpStatusCode.OK, Body) : throw new HttpRequestException("offline"), out _, out var clock);
		_ = await models.GetModelsAsync("tesla");
		online = false;
		clock.Advance(ApiVehicleModels.KeepFor + TimeSpan.FromMinutes(1));

		var read = await models.GetModelsAsync("tesla");

		read.Select(model => model.Name).Should().Equal("MODEL Y", "ROADSTER");
	}

	/// <summary>
	/// Verifies that cancelling the call by the caller is not hidden as an empty list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetModelsAsync_CancelledByTheCaller_ShouldThrow()
	{
		var cancelled = new CancellationToken(canceled: true);
		var models = Create(_ => throw new OperationCanceledException(cancelled), out _, out _);

		var act = async () => await models.GetModelsAsync("tesla", cancelled).ConfigureAwait(false);

		_ = await act.Should().ThrowAsync<OperationCanceledException>();
	}
	#endregion

	#region Argument Tests
	/// <summary>
	/// Verifies that the constructor rejects a missing argument.
	/// </summary>
	[Fact]
	public void Constructor_NullArguments_ShouldThrowArgumentNullException()
	{
		var factory = Substitute.For<IHttpClientFactory>();
		var clock = new FakeTimeProvider();

		var noFactory = () => new ApiVehicleModels(null!, clock, NullLogger<ApiVehicleModels>.Instance); // null on purpose: proves the guard clause rejects it
		var noClock = () => new ApiVehicleModels(factory, null!, NullLogger<ApiVehicleModels>.Instance); // null on purpose: proves the guard clause rejects it
		var noLogger = () => new ApiVehicleModels(factory, clock, null!); // null on purpose: proves the guard clause rejects it

		noFactory.Should().Throw<ArgumentNullException>();
		noClock.Should().Throw<ArgumentNullException>();
		noLogger.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
