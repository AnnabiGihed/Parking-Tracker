using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Commands.RecordEvent;
using ParkingTracker.Backend.Application.Features.Availability.Errors;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="RecordAvailabilityEventCommandHandler"/> (ADR-0045 sections 3, 4 and 6) with the ports replaced and
///              the real ledger: the refusals (feature off, unknown kind, no account, no consent, unknown segment), the events that are
///              accepted and not counted (a young account, an app below the minimum or without a version, a repeat), and the counted
///              event with the bucket of its receive time on both clock changes.
/// </summary>
public sealed class RecordAvailabilityEventCommandHandlerTests
{
	#region Fields
	/// <summary>
	/// The clock; 14:37 UTC on 2026-12-18, so the bucket starts at 14:30.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 18, 14, 37, 0, TimeSpan.Zero));

	/// <summary>
	/// The settings: on, and a minimum app version of 1.0.203.
	/// </summary>
	private readonly IAvailabilitySettings settings = Substitute.For<IAvailabilitySettings>();

	/// <summary>
	/// Reads the account.
	/// </summary>
	private readonly IAvailabilityAccountReader accounts = Substitute.For<IAvailabilityAccountReader>();

	/// <summary>
	/// Knows the segments.
	/// </summary>
	private readonly IAvailabilitySegmentStore segments = Substitute.For<IAvailabilitySegmentStore>();

	/// <summary>
	/// Takes the counters and the totals.
	/// </summary>
	private readonly IAvailabilityCountStore counts = Substitute.For<IAvailabilityCountStore>();

	/// <summary>
	/// The real ledger.
	/// </summary>
	private readonly ContributionLedger ledger;

	/// <summary>
	/// The account of the tests.
	/// </summary>
	private readonly Guid accountId = Guid.NewGuid();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RecordAvailabilityEventCommandHandlerTests"/> class with an old account that consents and a known segment.
	/// </summary>
	public RecordAvailabilityEventCommandHandlerTests()
	{
		ledger = new ContributionLedger();
		_ = settings.Enabled.Returns(true);
		_ = settings.MinimumAppVersion.Returns(new Version(1, 0, 203));
		_ = accounts.FindContributorAsync(accountId, Arg.Any<CancellationToken>()).Returns(new AvailabilityContributor(true, new DateOnly(2026, 1, 1)));
		_ = segments.ExistsAsync("seg", Arg.Any<CancellationToken>()).Returns(true);
	}
	#endregion

	#region Refusal Tests
	/// <summary>
	/// Verifies that an event while the feature is off is refused with the disabled error and touches nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_FeatureOff_ShouldRefuseAsDisabled()
	{
		_ = settings.Enabled.Returns(false);

		var result = await Handle("Left", "seg", "1.0.203");

		result.Error.Should().Be(AvailabilityErrors.Disabled);
		await accounts.DidNotReceive().FindContributorAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
		await counts.DidNotReceiveWithAnyArgs().RaiseAsync(default!, default, default, default);
	}

	/// <summary>
	/// Verifies that a kind that is not exactly Parked or Left, a number included, is a validation failure.
	/// </summary>
	/// <param name="kind">The kind that was sent.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("left")]
	[InlineData("1")]
	[InlineData("Arrived")]
	[InlineData("")]
	[InlineData(null)]
	public async Task Handle_UnknownKind_ShouldBeAValidationFailure(string? kind)
	{
		var result = await Handle(kind, "seg", "1.0.203");

		result.Error.Should().Be(AvailabilityErrors.KindUnsupported);
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
	}

	/// <summary>
	/// Verifies that an account without consent is refused with access denied, and that a missing account is an authentication failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithoutConsentOrAccount_ShouldRefuse()
	{
		_ = accounts.FindContributorAsync(accountId, Arg.Any<CancellationToken>()).Returns(new AvailabilityContributor(false, new DateOnly(2026, 1, 1)));
		var withoutConsent = await Handle("Left", "seg", "1.0.203");
		var withoutAccount = await new RecordAvailabilityEventCommandHandler(settings, accounts, segments, counts, ledger, clock)
			.Handle(new RecordAvailabilityEventCommand(Guid.NewGuid(), "Left", "seg", "1.0.203"), CancellationToken.None);

		withoutConsent.Error.Should().Be(AvailabilityErrors.ConsentMissing);
		withoutConsent.ResultExceptionType.Should().Be(ResultExceptionType.AccessDenied);
		withoutAccount.Error.Should().Be(SessionErrors.AccountUnknown);
		withoutAccount.ResultExceptionType.Should().Be(ResultExceptionType.AuthenticationRequired);
		await segments.DidNotReceiveWithAnyArgs().ExistsAsync(default!, default);
	}

	/// <summary>
	/// Verifies that a segment that is missing or unknown is a validation failure and counts nothing.
	/// </summary>
	/// <param name="segment">The segment that was sent.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("nope")]
	[InlineData("")]
	[InlineData(null)]
	public async Task Handle_UnknownSegment_ShouldBeAValidationFailure(string? segment)
	{
		var result = await Handle("Left", segment, "1.0.203");

		result.Error.Should().Be(AvailabilityErrors.SegmentUnknown);
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await counts.DidNotReceiveWithAnyArgs().RaiseAsync(default!, default, default, default);
	}
	#endregion

	#region Not Counted Tests
	/// <summary>
	/// Verifies that an account of 6 days is answered and not counted, and that on its 7th day the event counts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_AccountYoungerThanSevenDays_ShouldAcceptWithoutCounting()
	{
		_ = accounts.FindContributorAsync(accountId, Arg.Any<CancellationToken>()).Returns(new AvailabilityContributor(true, new DateOnly(2026, 12, 12)));
		var young = await Handle("Left", "seg", "1.0.203");
		_ = accounts.FindContributorAsync(accountId, Arg.Any<CancellationToken>()).Returns(new AvailabilityContributor(true, new DateOnly(2026, 12, 11)));
		var old = await Handle("Left", "seg", "1.0.203");

		young.IsSuccess.Should().BeTrue();
		old.IsSuccess.Should().BeTrue();
		await counts.Received(1).RaiseAsync("seg", ContributionKind.Left, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
		await counts.Received(1).AddDailyTotalsAsync(Arg.Any<DateOnly>(), 1, 0, 0, Arg.Any<CancellationToken>());
		await counts.Received(1).AddDailyTotalsAsync(Arg.Any<DateOnly>(), 1, 1, 0, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an app below the minimum, one that sends no version and one that sends text that is not a version are answered and not counted.
	/// </summary>
	/// <param name="version">The version header.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("1.0.202")]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("beta")]
	public async Task Handle_AppBelowTheMinimumOrWithoutAVersion_ShouldAcceptWithoutCounting(string? version)
	{
		var result = await Handle("Left", "seg", version);

		result.IsSuccess.Should().BeTrue();
		await counts.DidNotReceiveWithAnyArgs().RaiseAsync(default!, default, default, default);
		await counts.Received(1).AddDailyTotalsAsync(Arg.Any<DateOnly>(), 1, 0, 0, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the same contribution twice is answered twice and counted once, and that a refused event does not use up the voice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_RepeatedContribution_ShouldCountOnlyTheFirst()
	{
		_ = await Handle("Left", "seg", "1.0.100");
		_ = await Handle("Left", "seg", "1.0.203");
		var first = await Handle("Left", "seg", "1.0.203");
		var repeat = await Handle("Left", "seg", "1.0.203");

		first.IsSuccess.Should().BeTrue();
		repeat.IsSuccess.Should().BeTrue("the answer never tells a repeat from a count");
		await counts.Received(1).RaiseAsync("seg", ContributionKind.Left, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the same contribution is counted again exactly 30 minutes later, and not a second before, on the one reading of the
	/// clock that the ledger window and the bucket share.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ExactlyThirtyMinutesLater_ShouldCountAgainInTheNewBucket()
	{
		_ = await Handle("Left", "seg", "1.0.203");
		clock.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1));
		_ = await Handle("Left", "seg", "1.0.203");
		await counts.Received(1).RaiseAsync("seg", ContributionKind.Left, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());

		clock.Advance(TimeSpan.FromSeconds(1));
		var result = await Handle("Left", "seg", "1.0.203");

		result.IsSuccess.Should().BeTrue();
		await counts.Received(1).RaiseAsync("seg", ContributionKind.Left, new DateTimeOffset(2026, 12, 18, 15, 0, 0, TimeSpan.Zero), Arg.Any<CancellationToken>());
		await counts.Received(2).RaiseAsync("seg", ContributionKind.Left, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that when the counter write fails or is cancelled the event stays uncounted, because the write may have been committed and
	/// a released ledger entry would count the driver twice: the retry is answered with success and raises nothing.
	/// </summary>
	/// <param name="failure">The failure of the write.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[MemberData(nameof(WriteFailures))]
	public async Task Handle_AfterAFailedCounterWrite_ShouldAnswerSuccessOnRetryAndRaiseNothing(Exception failure)
	{
		_ = counts.RaiseAsync(Arg.Any<string>(), Arg.Any<ContributionKind>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(failure));

		var first = () => Handle("Left", "seg", "1.0.203");
		_ = await first.Should().ThrowAsync<Exception>();
		var retry = await Handle("Left", "seg", "1.0.203");

		retry.IsSuccess.Should().BeTrue();
		await counts.Received(1).RaiseAsync("seg", ContributionKind.Left, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that many events of one account at once raise the counter once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ConcurrentEventsFromOneAccount_ShouldRaiseTheCounterOnce()
	{
		await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Handle("Left", "seg", "1.0.203")));

		await counts.Received(1).RaiseAsync("seg", ContributionKind.Left, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
		await counts.Received(50).AddDailyTotalsAsync(Arg.Any<DateOnly>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Counted Tests
	/// <summary>
	/// Verifies that a counted event raises the counter of the 10-minute bucket of its receive time, and gives the daily totals one received and one counted event.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_CountedEvent_ShouldRaiseTheCounterOfTheReceiveBucket()
	{
		var result = await Handle("Parked", "seg", "1.0.203");

		result.IsSuccess.Should().BeTrue();
		await counts.Received(1).RaiseAsync("seg", ContributionKind.Parked, new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero), Arg.Any<CancellationToken>());
		await counts.Received(1).AddDailyTotalsAsync(new DateOnly(2026, 12, 18), 1, 1, 0, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the bucket and the Brussels day follow the clock on both days of a clock change: 01:05 UTC on 2026-03-29 is 03:05 in
	/// summer time, and the second 02:05 of 2026-10-25 is 01:05 UTC.
	/// </summary>
	/// <param name="receivedAt">The receive time in UTC.</param>
	/// <param name="bucket">The start of the bucket in UTC.</param>
	/// <param name="day">The Brussels day.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("2026-03-29T01:05:00+00:00", "2026-03-29T01:00:00+00:00", "2026-03-29")]
	[InlineData("2026-10-25T00:05:00+00:00", "2026-10-25T00:00:00+00:00", "2026-10-25")]
	[InlineData("2026-10-25T01:05:00+00:00", "2026-10-25T01:00:00+00:00", "2026-10-25")]
	[InlineData("2026-12-18T23:15:00+00:00", "2026-12-18T23:10:00+00:00", "2026-12-19")]
	public async Task Handle_AroundAClockChange_ShouldCutTheBucketAndTheDayOnTheBrusselsClock(string receivedAt, string bucket, string day)
	{
		var eventClock = new FakeTimeProvider(DateTimeOffset.Parse(receivedAt, CultureInfo.InvariantCulture));
		var handler = new RecordAvailabilityEventCommandHandler(settings, accounts, segments, counts, new ContributionLedger(), eventClock);

		_ = await handler.Handle(new RecordAvailabilityEventCommand(accountId, "Left", "seg", "1.0.203"), CancellationToken.None);

		await counts.Received(1).RaiseAsync("seg", ContributionKind.Left, DateTimeOffset.Parse(bucket, CultureInfo.InvariantCulture), Arg.Any<CancellationToken>());
		await counts.Received(1).AddDailyTotalsAsync(DateOnly.Parse(day, CultureInfo.InvariantCulture), 1, 1, 0, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the handler refuses a missing port or clock.
	/// </summary>
	[Fact]
	public void Constructor_MissingArgument_ShouldBeRefused()
	{
		((Func<object>)(() => new RecordAvailabilityEventCommandHandler(null!, accounts, segments, counts, ledger, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new RecordAvailabilityEventCommandHandler(settings, null!, segments, counts, ledger, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new RecordAvailabilityEventCommandHandler(settings, accounts, null!, counts, ledger, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new RecordAvailabilityEventCommandHandler(settings, accounts, segments, null!, ledger, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new RecordAvailabilityEventCommandHandler(settings, accounts, segments, counts, null!, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new RecordAvailabilityEventCommandHandler(settings, accounts, segments, counts, ledger, null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Test Data
	/// <summary>
	/// Gets the failures of a counter write: a database error and a cancelled request.
	/// </summary>
	public static TheoryData<Exception> WriteFailures => new()
	{
		new InvalidOperationException("write failed"),
		new OperationCanceledException(),
	};
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sends an event of the account of the tests.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <param name="segment">The segment.</param>
	/// <param name="appVersion">The app version header.</param>
	/// <returns>A task with the result of the handler.</returns>
	private Task<Result> Handle(string? kind, string? segment, string? appVersion)
	{
		return new RecordAvailabilityEventCommandHandler(settings, accounts, segments, counts, ledger, clock)
			.Handle(new RecordAvailabilityEventCommand(accountId, kind, segment, appVersion), CancellationToken.None);
	}
	#endregion
}
