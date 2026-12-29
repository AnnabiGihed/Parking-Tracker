using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Infrastructure.Features.Sectors;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests that <see cref="ApiReferenceData"/> reads the reference data from the API once, keeps it in memory, revalidates it with
///              the entity tag, and answers <c>ReferenceData.Unavailable</c>, never an empty set, when the API cannot give it.
/// </summary>
public sealed class ApiReferenceDataTests
{
	#region Constants
	/// <summary>
	/// An answer with one municipality, one City sector, one tolerance sector and one vehicle make.
	/// </summary>
	private const string Body = """
		{"municipalities":[{"id":"x","name":"X","nameNl":"Xn","mu":"X1","kind":"Streets","prefixes":["A"],"lims":[],"noteKey":null}],
		"citySectors":[{"id":"s1","name":"S1","nameNl":"S1n","municipality":null,"area":{"south":1,"west":2,"north":3,"east":4},"sources":[{"url":"https://example.test/a.pdf","eTag":null,"length":5,"lastModified":null,"sha256":"ab"}],"streets":[{"frenchName":"Rue","dutchName":"Straat","odd":"","even":"2-4","postcode":"1000"}],"tolerances":[]}],
		"toleranceSectors":[{"id":"t1","name":"T1","nameNl":"T1n","municipality":"x","area":null,"sources":[],"streets":[],"tolerances":[{"code":"c","label":"L","commune":"X","streets":[{"frenchName":"Rue","dutchName":"Straat","odd":"","even":"","postcode":null}]}]}],
		"vehicleMakes":[{"code":"renault","name":"Renault"}],
		"asOf":{"municipalities":"2026-12-01T00:00:00+00:00","citySectors":"2026-12-01T00:00:00+00:00","toleranceSectors":"2026-12-01T00:00:00+00:00","vehicleMakes":"2026-12-01T00:00:00+00:00"}}
		""";
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds the reference data over a stub of the API.
	/// </summary>
	/// <param name="respond">Answers each request.</param>
	/// <param name="handler">The stub, to inspect the requests.</param>
	/// <param name="clock">The clock the reference data reads.</param>
	/// <returns>The reference data.</returns>
	private static ApiReferenceData Create(Func<HttpRequestMessage, HttpResponseMessage> respond, out StubHttpMessageHandler handler, out FakeTimeProvider clock)
	{
		var stub = new StubHttpMessageHandler((request, _) => Task.FromResult(respond(request)));
		handler = stub;
		clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero));
		var factory = Substitute.For<IHttpClientFactory>();
		factory.CreateClient(ApiReferenceData.ClientName).Returns(_ => new HttpClient(stub, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test/") });
		return new ApiReferenceData(factory, clock, NullLogger<ApiReferenceData>.Instance);
	}

	/// <summary>
	/// Builds the answer of a successful read, with its entity tag.
	/// </summary>
	/// <returns>The answer.</returns>
	private static HttpResponseMessage Found()
	{
		var response = StubHttpMessageHandler.Text(HttpStatusCode.OK, Body);
		response.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
		return response;
	}
	#endregion

	#region Low-Emission Zone Tests
	/// <summary>
	/// Verifies that an answer of an earlier server, without the rules, is read and carries none.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_AnswerWithoutZoneRules_ShouldCarryNone()
	{
		var data = Create(_ => Found(), out _, out _);

		var read = await data.GetReferenceDataAsync();

		read.Value.LowEmissionZone.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the rules are mapped and that a row with a fuel group or step this version does not know is left out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_AnswerWithZoneRules_ShouldLeaveUnknownValuesOut()
	{
		const string Zone = """
			,"lowEmissionZone":{"rulesReadOn":"2026-12-28","rules":[
			{"fuelGroup":"Diesel","step":"Euro6","allowed":true,"lastAllowedDay":"2027-12-31"},
			{"fuelGroup":"Petrol","step":"Euro2","allowed":false,"lastAllowedDay":null},
			{"fuelGroup":"Methanol","step":"Euro6","allowed":true,"lastAllowedDay":null},
			{"fuelGroup":"Diesel","step":"Euro7","allowed":true,"lastAllowedDay":null},
			{"fuelGroup":"2","step":"6","allowed":true,"lastAllowedDay":null}]}}
			""";
		var body = Body.TrimEnd()[..^1] + Zone;
		var data = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, body), out _, out _);

		var read = await data.GetReferenceDataAsync();

		var rules = read.Value.LowEmissionZone!;
		rules.ReadOn.Should().Be(new DateOnly(2026, 12, 28));
		rules.Rules.Should().Equal(
			new LowEmissionRule(LowEmissionFuelGroup.Diesel, LowEmissionStep.Euro6, true, new DateOnly(2027, 12, 31)),
			new LowEmissionRule(LowEmissionFuelGroup.Petrol, LowEmissionStep.Euro2, false, null));
	}
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that the primer of the emulator test fills the memory copy from the JSON of the answer, never asks the server and never revalidates.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Prime_Json_ShouldServeItWithoutTheServerAndNeverRevalidate()
	{
		var data = Create(_ => throw new HttpRequestException("down"), out var handler, out var clock);

		var primed = data.Prime(Body);
		clock.Advance(TimeSpan.FromDays(2));
		var served = await data.GetReferenceDataAsync();

		primed.IsSuccess.Should().BeTrue();
		served.IsSuccess.Should().BeTrue();
		handler.Requests.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a JSON that is not an answer is refused and leaves nothing in memory.
	/// </summary>
	/// <param name="json">The JSON given to the primer.</param>
	[Theory]
	[InlineData("not json")]
	[InlineData("null")]
	[InlineData("{\"municipalities\":[{\"kind\":\"Nonsense\"}]}")]
	public void Prime_NotAnAnswer_ShouldBeRefused(string json)
	{
		var data = Create(_ => throw new HttpRequestException("down"), out _, out _);

		var result = data.Prime(json);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(AccountErrors.ReferenceDataUnavailableCode);
	}

	/// <summary>
	/// Verifies that the answer is turned into the domain records, with the reading of an empty cell that each kind of street row has.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetReferenceDataAsync_Ok_ShouldMapTheAnswer()
	{
		var data = Create(_ => Found(), out _, out _);

		var result = await data.GetReferenceDataAsync();

		result.IsSuccess.Should().BeTrue();
		result.Value.Municipalities.Single().Kind.Should().Be(MunicipalityKind.Streets);
		result.Value.CitySectors.Single().Streets.Single().EmptyMeansWholeSide.Should().BeTrue();
		result.Value.ToleranceSectors.Single().Tolerances.Single().Streets.Single().EmptyMeansWholeSide.Should().BeFalse();
		result.Value.CitySectors.Single().Area!.North.Should().Be(3);
		result.Value.VehicleMakes.Should().ContainSingle().Which.Should().Be(new VehicleMakeEntry("renault", "Renault", []));
	}

	/// <summary>
	/// Verifies that an answer without the vehicle makes, as a server that predates the field sends it, reads as an empty list.
	/// </summary>
	/// <param name="makes">The vehicle makes member of the answer, or an empty text to leave it out.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData("")]
	[InlineData("\"vehicleMakes\":null,")]
	[InlineData("\"vehicleMakes\":[],")]
	public async Task GetReferenceDataAsync_WithoutVehicleMakes_ShouldReadAnEmptyList(string makes)
	{
		var body = Body.Replace("\"vehicleMakes\":[{\"code\":\"renault\",\"name\":\"Renault\"}],", makes, StringComparison.Ordinal)
			.Replace(",\"vehicleMakes\":\"2026-12-01T00:00:00+00:00\"", string.Empty, StringComparison.Ordinal);
		var data = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, body), out _, out _);

		var result = await data.GetReferenceDataAsync();

		result.IsSuccess.Should().BeTrue();
		result.Value.VehicleMakes.Should().BeEmpty();
		result.Value.Municipalities.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a second call inside the hour is served from memory without a request.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetReferenceDataAsync_SecondCallInsideTheHour_ShouldNotAskTheServer()
	{
		var data = Create(_ => Found(), out var handler, out var clock);
		_ = await data.GetReferenceDataAsync();
		clock.Advance(TimeSpan.FromMinutes(59));

		var second = await data.GetReferenceDataAsync();

		second.IsSuccess.Should().BeTrue();
		handler.Requests.Should().HaveCount(1);
	}
	#endregion

	#region Revalidation Tests
	/// <summary>
	/// Verifies that after the hour the entity tag is sent and a 304 keeps the copy in memory.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetReferenceDataAsync_AfterTheHour_ShouldSendTheEntityTagAndKeepTheCopyOn304()
	{
		var seenTags = new List<string>();
		var data = Create(
			request =>
			{
				seenTags.AddRange(request.Headers.IfNoneMatch.Select(tag => tag.Tag));
				return seenTags.Count == 0 ? Found() : new HttpResponseMessage(HttpStatusCode.NotModified);
			},
			out var handler,
			out var clock);
		var first = await data.GetReferenceDataAsync();
		clock.Advance(ApiReferenceData.RevalidateAfter + TimeSpan.FromSeconds(1));

		var second = await data.GetReferenceDataAsync();

		seenTags.Should().Equal("\"v1\"");
		second.Value.Should().BeSameAs(first.Value);
		handler.Requests.Should().HaveCount(2);
	}

	/// <summary>
	/// Verifies that a new 200 after the hour replaces the copy.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetReferenceDataAsync_ChangedAnswerAfterTheHour_ShouldReplaceTheCopy()
	{
		var calls = 0;
		var data = Create(
			_ =>
			{
				calls++;
				return calls == 1 ? Found() : StubHttpMessageHandler.Text(HttpStatusCode.OK, Body.Replace("\"name\":\"X\"", "\"name\":\"Y\"", StringComparison.Ordinal));
			},
			out _,
			out var clock);
		_ = await data.GetReferenceDataAsync();
		clock.Advance(ApiReferenceData.RevalidateAfter);

		var second = await data.GetReferenceDataAsync();

		second.Value.Municipalities.Single().Name.Should().Be("Y");
	}

	/// <summary>
	/// Verifies that a revalidation that fails keeps answering the copy in memory.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetReferenceDataAsync_RevalidationFails_ShouldKeepAnsweringTheCopy()
	{
		var calls = 0;
		var data = Create(_ => ++calls == 1 ? Found() : StubHttpMessageHandler.Text(HttpStatusCode.ServiceUnavailable, "{}"), out _, out var clock);
		var first = await data.GetReferenceDataAsync();
		clock.Advance(ApiReferenceData.RevalidateAfter);

		var second = await data.GetReferenceDataAsync();

		second.IsSuccess.Should().BeTrue();
		second.Value.Should().BeSameAs(first.Value);
	}

	/// <summary>
	/// Verifies that after a failed revalidation the copy is served for a minute without a new request, and that the server is asked again after it.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetReferenceDataAsync_RevalidationFails_ShouldBackOffForAMinute()
	{
		var calls = 0;
		var data = Create(_ => ++calls == 1 ? Found() : StubHttpMessageHandler.Text(HttpStatusCode.ServiceUnavailable, "{}"), out var handler, out var clock);
		_ = await data.GetReferenceDataAsync();
		clock.Advance(ApiReferenceData.RevalidateAfter);
		_ = await data.GetReferenceDataAsync();
		var asked = handler.Requests.Count;

		clock.Advance(ApiReferenceData.RetryAfterFailure - TimeSpan.FromSeconds(1));
		var inside = await data.GetReferenceDataAsync();
		handler.Requests.Should().HaveCount(asked);
		clock.Advance(TimeSpan.FromSeconds(1));
		_ = await data.GetReferenceDataAsync();

		inside.IsSuccess.Should().BeTrue();
		handler.Requests.Should().HaveCount(asked + 1);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that an answer that is not a success, with nothing in memory, is the failure <c>ReferenceData.Unavailable</c>.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task GetReferenceDataAsync_NoSuccessAndNothingInMemory_ShouldFailWithUnavailable(HttpStatusCode status)
	{
		var data = Create(_ => StubHttpMessageHandler.Text(status, "{}"), out _, out _);

		var result = await data.GetReferenceDataAsync();

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(AccountErrors.ReferenceDataUnavailableCode);
	}

	/// <summary>
	/// Verifies that an unreadable body is a failure, not an empty set.
	/// </summary>
	/// <param name="body">The body of the answer.</param>
	/// <returns>A task that completes when the check is done.</returns>
	[Theory]
	[InlineData("not json")]
	[InlineData("null")]
	public async Task GetReferenceDataAsync_UnreadableBody_ShouldFailWithUnavailable(string body)
	{
		var data = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, body), out _, out _);

		var result = await data.GetReferenceDataAsync();

		result.Error.Code.Should().Be(AccountErrors.ReferenceDataUnavailableCode);
	}

	/// <summary>
	/// Verifies that a municipality of an unknown kind is a failure.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetReferenceDataAsync_UnknownMunicipalityKind_ShouldFailWithUnavailable()
	{
		var data = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, Body.Replace("\"Streets\"", "\"Nonsense\"", StringComparison.Ordinal)), out _, out _);

		var result = await data.GetReferenceDataAsync();

		result.Error.Code.Should().Be(AccountErrors.ReferenceDataUnavailableCode);
	}

	/// <summary>
	/// Verifies that a connection failure with nothing in memory is a failure, and that the next call asks again.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task GetReferenceDataAsync_ConnectionFails_ShouldFailAndRetryOnTheNextCall()
	{
		var calls = 0;
		var data = Create(_ => ++calls == 1 ? throw new HttpRequestException("down") : Found(), out _, out _);

		var first = await data.GetReferenceDataAsync();
		var second = await data.GetReferenceDataAsync();

		first.Error.Code.Should().Be(AccountErrors.ReferenceDataUnavailableCode);
		second.IsSuccess.Should().BeTrue();
	}
	#endregion
}
