using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarWidgetReader"/>: every state and status, the street, the time line, the next change and
///              that nothing is called free when it could not be read.
/// </summary>
public sealed class CarWidgetReaderTests : IDisposable
{
	#region Static Instances
	/// <summary>
	/// Monday 16 November 2026, 06:00 in Brussels.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 16, 5, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// A car parked on the street, saved without words as the app does.
	/// </summary>
	private static readonly ParkedCar Car = new(new GeoPoint(50.8250, 4.3606), Now, "Paid parking", string.Empty, 8);
	#endregion

	#region Fields
	/// <summary>
	/// The token store substitute.
	/// </summary>
	private readonly ISessionTokenStore sessions = Substitute.For<ISessionTokenStore>();

	/// <summary>
	/// The settings substitute.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The side of the shared car; by default sharing is not possible.
	/// </summary>
	private readonly ICarShareStore shares = Substitute.For<ICarShareStore>();

	/// <summary>
	/// The server side of a shared car.
	/// </summary>
	private readonly ICarShareClient shareClient = Substitute.For<ICarShareClient>();

	/// <summary>
	/// The mediator substitute.
	/// </summary>
	private readonly ISender sender = Substitute.For<ISender>();

	/// <summary>
	/// The provider of the scopes.
	/// </summary>
	private readonly ServiceProvider provider;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(Now);

	/// <summary>
	/// The reader under test.
	/// </summary>
	private readonly CarWidgetReader reader;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarWidgetReaderTests"/> class with a signed-in user, a car and a paid answer.
	/// </summary>
	public CarWidgetReaderTests()
	{
		provider = new ServiceCollection()
			.AddSingleton(sender)
			.AddSingleton<ICarDecider>(new CarDecider(sender, shares, shareClient, Substitute.For<IClientConfigProvider>(), settings, clock))
			.BuildServiceProvider();
		reader = new CarWidgetReader(sessions, settings, provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<CarWidgetReader>.Instance);
		sessions.GetAsync(Arg.Any<CancellationToken>()).Returns(new SessionTokens("access", Now.AddHours(1), "refresh"));
		settings.GetCarAsync().Returns(Car);
		Answer(Decision(Verdict.Pay));
	}
	#endregion

	#region Shared Car Tests
	/// <summary>
	/// Verifies that the second person's widget decides nothing with their own card and shows no verdict without an answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_MemberWithoutAnAnswer_ShouldNotDecideWithTheOwnCard()
	{
		shares.IsSharingPossible.Returns(true);
		shares.Current.Returns(new CarShareStatus(CarShareRole.Member, null, null, "key"));
		shares.RefreshAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		shareClient.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarAnswer>(new Error("x", "y")));

		_ = await reader.ReadAsync();

		await shareClient.Received(1).GetAnswerAsync(Arg.Any<CancellationToken>());
		await sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region State Tests
	/// <summary>
	/// Verifies that without tokens nothing else is read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_SignedOut_ShouldReadNothingElse()
	{
		sessions.GetAsync(Arg.Any<CancellationToken>()).Returns((SessionTokens?)null);

		var content = await reader.ReadAsync();

		content.State.Should().Be(CarWidgetState.SignedOut);
		await settings.DidNotReceive().GetCarAsync();
	}

	/// <summary>
	/// Verifies the state without a car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_NoCar_ShouldSaySo()
	{
		settings.GetCarAsync().Returns((ParkedCar?)null);

		(await reader.ReadAsync()).State.Should().Be(CarWidgetState.NoCar);
	}

	/// <summary>
	/// Verifies the status of each verdict.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="expected">The status.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(Verdict.Free, CarWidgetStatus.Free)]
	[InlineData(Verdict.FreeNow, CarWidgetStatus.FreeNow)]
	[InlineData(Verdict.Pay, CarWidgetStatus.Pay)]
	[InlineData(Verdict.ParkingDisc, CarWidgetStatus.ParkingDisc)]
	[InlineData(Verdict.CheckCard, CarWidgetStatus.CheckCard)]
	[InlineData(Verdict.CheckSigns, CarWidgetStatus.CheckSigns)]
	[InlineData(Verdict.TimeLimited, CarWidgetStatus.CheckSigns)]
	[InlineData(Verdict.CheckNumber, CarWidgetStatus.CheckNumber)]
	[InlineData(Verdict.Reserved, CarWidgetStatus.Reserved)]
	public async Task ReadAsync_Verdict_ShouldGiveTheStatus(Verdict verdict, CarWidgetStatus expected)
	{
		Answer(Decision(verdict));

		var content = await reader.ReadAsync();

		content.State.Should().Be(CarWidgetState.Parked);
		content.Status.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a car in a car park is not decided and has no street.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_CarPark_ShouldNotAsk()
	{
		settings.GetCarAsync().Returns(Car with { PlaceKind = ParkingPlaceKind.CarParkGuessed, Where = "Centre" });

		var content = await reader.ReadAsync();

		content.Status.Should().Be(CarWidgetStatus.CarPark);
		content.Street.Should().BeEmpty();
		await sender.DidNotReceiveWithAnyArgs().Send<SpotDecision>(default!, default);
	}

	/// <summary>
	/// Verifies that what cannot be checked is unavailable, never free, and keeps the street.
	/// </summary>
	/// <param name="failure">0 an unchecked answer, 1 a failed query, 2 a throwing query, 3 a timer that cannot be read.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public async Task ReadAsync_CannotCheck_ShouldBeUnavailableWithTheStreet(int failure)
	{
		settings.GetCarAsync().Returns(Car with { Where = "Rue des Tilleuls Bleus 4" });
		switch (failure)
		{
			case 0:
				Answer(Decision(Verdict.CantVerify));
				break;
			case 1:
				sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(new Error("Test.Failed", "Failed")));
				break;
			case 2:
				sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("source"));
				break;
			default:
				settings.GetTimerAsync().ThrowsAsync(new SavedDataUnreadableException("unreadable", "Test.Unreadable", false));
				break;
		}

		var content = await reader.ReadAsync();

		content.Should().Be(new CarWidgetContent(CarWidgetState.Unavailable, "Rue des Tilleuls Bleus"));
	}

	/// <summary>
	/// Verifies that a car that cannot be read is unavailable, not "no car".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_UnreadableCar_ShouldBeUnavailable()
	{
		settings.GetCarAsync().ThrowsAsync(new SavedDataUnreadableException("unreadable", "Test.Unreadable", false));

		(await reader.ReadAsync()).Should().Be(new CarWidgetContent(CarWidgetState.Unavailable));
	}
	#endregion

	#region Street Tests
	/// <summary>
	/// Verifies that a car saved without words takes the street of the decision, in the language of the app.
	/// </summary>
	/// <param name="language">The language.</param>
	/// <param name="expected">The street.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("en", "Rue des Tilleuls Bleus")]
	[InlineData("fr", "Rue des Tilleuls Bleus")]
	[InlineData("nl", "Blauwelindestraat")]
	public async Task ReadAsync_CarWithoutWords_ShouldNameTheStreetOfTheDecision(string language, string expected)
	{
		var surface = new ZoneSurface("1", "Rue des Tilleuls Bleus", "Blauwelindestraat", "IXELLES", 1, null, new SurfaceShape([]));
		Answer(Decision(Verdict.Pay) with { Zone = new ZoneReading(surface, null, null) });
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

		(await reader.ReadAsync()).Street.Should().Be(expected);
	}
	#endregion

	#region Time Line Tests
	/// <summary>
	/// Verifies that free now says when paying starts, and that this is the next change.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_FreeNow_ShouldSayWhenPayingStarts()
	{
		Answer(Decision(Verdict.FreeNow));
		var start = new DateTimeOffset(2026, 11, 16, 8, 0, 0, TimeSpan.Zero);

		var content = await reader.ReadAsync();

		content.TimeKind.Should().Be(CarWidgetTimeKind.PaidHoursStart);
		content.TimeAt.Should().Be(start);
		content.NextChange.Should().Be(start);
	}

	/// <summary>
	/// Verifies that a start on another day also asks for a drawing at midnight, when the weekday goes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_StartOnAnotherDay_ShouldChangeAtMidnight()
	{
		clock.SetUtcNow(new DateTimeOffset(2026, 11, 21, 21, 0, 0, TimeSpan.Zero));
		Answer(Decision(Verdict.FreeNow));

		(await reader.ReadAsync()).NextChange.Should().Be(new DateTimeOffset(2026, 11, 21, 23, 0, 0, TimeSpan.Zero));
	}

	/// <summary>
	/// Verifies that during the paid hours there is no time line and the next change is their end.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_PayDuringPaidHours_ShouldChangeAtTheEnd()
	{
		clock.SetUtcNow(new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero));

		var content = await reader.ReadAsync();

		content.TimeKind.Should().Be(CarWidgetTimeKind.None);
		content.NextChange.Should().Be(new DateTimeOffset(2026, 11, 16, 20, 0, 0, TimeSpan.Zero));
	}

	/// <summary>
	/// Verifies that a running timer comes before the start of the paid hours, and an ended one does not count.
	/// </summary>
	/// <param name="minutes">Where the timer ends, from now.</param>
	/// <param name="expected">The time line.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(60, CarWidgetTimeKind.TimerUntil)]
	[InlineData(-1, CarWidgetTimeKind.PaidHoursStart)]
	public async Task ReadAsync_Timer_ShouldComeFirstWhileItRuns(int minutes, CarWidgetTimeKind expected)
	{
		Answer(Decision(Verdict.FreeNow));
		settings.GetTimerAsync().Returns(new ParkingTimer(Now.AddMinutes(minutes), 60));

		var content = await reader.ReadAsync();

		content.TimeKind.Should().Be(expected);
		content.NextChange.Should().Be(minutes > 0 ? Now.AddMinutes(minutes) : new DateTimeOffset(2026, 11, 16, 8, 0, 0, TimeSpan.Zero));
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		provider.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds an answer with a rule that is paid Monday to Saturday from 09:00 to 21:00.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <returns>The answer.</returns>
	private static SpotDecision Decision(Verdict verdict)
	{
		var days = new HashSet<DayOfWeek>(Enum.GetValues<DayOfWeek>().Where(day => day != DayOfWeek.Sunday));
		var rule = new ParkingRule(ZoneType.Payable, null, days, "09:00", "21:00", false, 1m, null, null, null);
		return new SpotDecision(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable), [], rule, null, null);
	}

	/// <summary>
	/// Makes the query answer with a decision.
	/// </summary>
	/// <param name="decision">The answer.</param>
	private void Answer(SpotDecision decision)
	{
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(decision));
	}
	#endregion
}
