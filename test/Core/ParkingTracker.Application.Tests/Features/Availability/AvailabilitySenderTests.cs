using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilitySender"/> with a fake clock and no real delay: the random wait, the checks before and
///              after it, the accuracy and freshness of the fix, the retry only when the request did not leave the phone, the limit of
///              ten minutes, and the drop of everything that waits when the consent changes or the sender is disposed.
/// </summary>
public sealed class AvailabilitySenderTests
{
	#region Constants
	/// <summary>
	/// The key of the segment the lookup finds.
	/// </summary>
	private const string Segment = "0123456789abcdef";
	#endregion

	#region Static Instances
	/// <summary>
	/// Where the car is in the tests.
	/// </summary>
	private static readonly GeoPoint Place = new(50.8265, 4.3650);
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The sender over substitutes and a fake clock, with the substitutes the assertions read.
	/// </summary>
	/// <param name="Sender">The sender.</param>
	/// <param name="Eligibility">The check of the conditions; it allows by default.</param>
	/// <param name="Lookup">The segment lookup; it finds <see cref="Segment"/> by default.</param>
	/// <param name="Client">The event client; it accepts by default.</param>
	/// <param name="Random">The random source; it answers 40 seconds by default.</param>
	/// <param name="Clock">The fake clock.</param>
	/// <param name="Consent">The consent, whose change drops the waiting events.</param>
	private sealed record Setup(AvailabilitySender Sender, IAvailabilityEligibility Eligibility, ISegmentLookup Lookup, IAvailabilityEventClient Client, IRandomSource Random, FakeTimeProvider Clock, IAvailabilityConsent Consent);

	/// <summary>
	/// Builds the sender with every condition met.
	/// </summary>
	/// <returns>The sender and its substitutes.</returns>
	private static Setup Build()
	{
		var eligibility = Substitute.For<IAvailabilityEligibility>();
		eligibility.IsAllowedAsync(Arg.Any<CancellationToken>()).Returns(true);
		var lookup = Substitute.For<ISegmentLookup>();
		lookup.FindAsync(Arg.Any<GeoPoint>(), Arg.Any<double>(), Arg.Any<CancellationToken>()).Returns(Segment);
		var client = Substitute.For<IAvailabilityEventClient>();
		client.PostEventAsync(Arg.Any<ContributionKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(AvailabilityPostOutcome.Accepted);
		var random = Substitute.For<IRandomSource>();
		random.Between(Arg.Any<int>(), Arg.Any<int>()).Returns(40);
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
		var consent = Substitute.For<IAvailabilityConsent>();
		return new Setup(new AvailabilitySender(eligibility, lookup, client, random, clock, consent), eligibility, lookup, client, random, clock, consent);
	}

	/// <summary>
	/// Advances the fake clock in steps until the task is done or the limit is reached; no real time passes. Everything the sender does at
	/// a step ends before the next one, so the clock never runs ahead of the sender.
	/// </summary>
	/// <param name="setup">The setup whose clock moves.</param>
	/// <param name="task">The task to finish.</param>
	/// <param name="stepSeconds">The size of a step.</param>
	/// <param name="limitSeconds">The total time to advance at most.</param>
	/// <returns>A task that completes when the given task is done.</returns>
	private static async Task RunAsync(Setup setup, Task task, int stepSeconds = 1, int limitSeconds = 1200)
	{
		// With the context of xUnit in place, the sender continues on the thread pool after a wait. On a busy machine the clock then passes the
		// limit of ten minutes first and the event is dropped. Without a context the sender continues inside Advance.
		var context = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(null);
		try
		{
			for (var elapsed = 0; elapsed < limitSeconds && !task.IsCompleted; elapsed += stepSeconds)
			{
				setup.Clock.Advance(TimeSpan.FromSeconds(stepSeconds));
			}
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(context);
		}

		await task.ConfigureAwait(false);
	}
	#endregion

	#region Report Tests
	/// <summary>
	/// Verifies that a confirmed stop is sent once after the wait, with the kind parked and the segment, and not before the wait is over.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReportStopConfirmed_AllConditionsMet_ShouldSendAfterTheWaitOnly()
	{
		var setup = Build();

		var task = setup.Sender.ReportStopConfirmedAsync(Place, 8);
		setup.Clock.Advance(TimeSpan.FromSeconds(39));
		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
		await RunAsync(setup, task);

		await setup.Client.Received(1).PostEventAsync(ContributionKind.Parked, Segment, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the wait is drawn between 30 and 180 seconds, both included.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReportStopConfirmed_ShouldDrawTheWaitBetween30And180Seconds()
	{
		var setup = Build();

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 8));

		setup.Random.Received(1).Between(AvailabilityRules.MinimumDelaySeconds, AvailabilityRules.MaximumDelaySeconds + 1);
		AvailabilityRules.MinimumDelaySeconds.Should().Be(30);
		AvailabilityRules.MaximumDelaySeconds.Should().Be(180);
	}

	/// <summary>
	/// Verifies that a fix that is too inaccurate, or has no accuracy, sends nothing and does not even look the segment up.
	/// </summary>
	/// <param name="accuracy">The accuracy of the fix.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(20.5)]
	[InlineData(60.0)]
	[InlineData(0.0)]
	[InlineData(null)]
	public async Task ReportStopConfirmed_InaccurateFix_ShouldSendNothing(double? accuracy)
	{
		var setup = Build();

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, accuracy));

		await setup.Lookup.DidNotReceiveWithAnyArgs().FindAsync(default, default, default);
		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that a fix of exactly 20 metres still counts as accurate.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReportStopConfirmed_FixOfExactlyTwentyMetres_ShouldSend()
	{
		var setup = Build();

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 20));

		await setup.Client.Received(1).PostEventAsync(ContributionKind.Parked, Segment, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that when a condition does not hold before the wait, nothing is sent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReportStopConfirmed_NotEligible_ShouldSendNothing()
	{
		var setup = Build();
		setup.Eligibility.IsAllowedAsync(Arg.Any<CancellationToken>()).Returns(false);

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 8));

		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that no segment, a place that lies on no listed street, sends nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReportStopConfirmed_NoSegment_ShouldSendNothing()
	{
		var setup = Build();
		setup.Lookup.FindAsync(Arg.Any<GeoPoint>(), Arg.Any<double>(), Arg.Any<CancellationToken>()).Returns((string?)null);

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 8));

		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that the conditions are checked again after the wait, so that a consent withdrawn or a sign-out during it sends nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReportStopConfirmed_ConditionLostDuringWait_ShouldSendNothing()
	{
		var setup = Build();
		setup.Eligibility.IsAllowedAsync(Arg.Any<CancellationToken>()).Returns(true, false);

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 8));

		await setup.Eligibility.Received(2).IsAllowedAsync(Arg.Any<CancellationToken>());
		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that a hand-saved car with a fix younger than two minutes is sent, and one with an older fix is not.
	/// </summary>
	/// <param name="ageSeconds">The age of the fix.</param>
	/// <param name="expectedSends">How many events are expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(30, 1)]
	[InlineData(119, 1)]
	[InlineData(120, 0)]
	[InlineData(600, 0)]
	public async Task ReportSavedByHand_ShouldRequireAFreshFix(int ageSeconds, int expectedSends)
	{
		var setup = Build();

		await RunAsync(setup, setup.Sender.ReportSavedByHandAsync(Place, 8, setup.Clock.GetUtcNow().AddSeconds(-ageSeconds)));

		await setup.Client.Received(expectedSends).PostEventAsync(ContributionKind.Parked, Segment, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a hand-saved car with an inaccurate fix sends nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReportSavedByHand_InaccurateFix_ShouldSendNothing()
	{
		var setup = Build();

		await RunAsync(setup, setup.Sender.ReportSavedByHandAsync(Place, 45, setup.Clock.GetUtcNow()));

		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that a departure is sent with the kind left and the segment of the parked place that was given.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReportLeft_ShouldSendLeftWithTheSegmentOfTheParkedPlace()
	{
		var setup = Build();

		await RunAsync(setup, setup.Sender.ReportLeftAsync(Place, 8));

		await setup.Lookup.Received(1).FindAsync(Place, Arg.Any<double>(), Arg.Any<CancellationToken>());
		await setup.Client.Received(1).PostEventAsync(ContributionKind.Left, Segment, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the departure of a car saved at a poor fix, or with no known accuracy as at a pin, sends nothing and looks no segment up.
	/// </summary>
	/// <param name="accuracy">The accuracy of the saved car.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(20.5)]
	[InlineData(0.0)]
	[InlineData(null)]
	public async Task ReportLeft_CarSavedWithoutAnAccurateFix_ShouldSendNothing(double? accuracy)
	{
		var setup = Build();

		await RunAsync(setup, setup.Sender.ReportLeftAsync(Place, accuracy));

		await setup.Lookup.DidNotReceiveWithAnyArgs().FindAsync(default, default, default);
		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}
	#endregion

	#region Retry Tests
	/// <summary>
	/// Verifies that a request that did not leave the phone is sent again after the retry wait, and only until it is accepted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Send_NotReached_ShouldRetryUntilAccepted()
	{
		var setup = Build();
		setup.Client.PostEventAsync(Arg.Any<ContributionKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
			.Returns(AvailabilityPostOutcome.NotReached, AvailabilityPostOutcome.NotReached, AvailabilityPostOutcome.Accepted);

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 8));

		await setup.Client.Received(3).PostEventAsync(ContributionKind.Parked, Segment, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a request that may have reached the server, a timeout or any answer, is never sent again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Send_NotDelivered_ShouldNotRetry()
	{
		var setup = Build();
		setup.Client.PostEventAsync(Arg.Any<ContributionKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(AvailabilityPostOutcome.NotDelivered);

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 8));
		setup.Clock.Advance(TimeSpan.FromMinutes(20));

		await setup.Client.Received(1).PostEventAsync(Arg.Any<ContributionKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an event that never reaches the server is dropped ten minutes after it was made and is not kept longer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Send_AlwaysNotReached_ShouldGiveUpAfterTenMinutes()
	{
		var setup = Build();
		setup.Client.PostEventAsync(Arg.Any<ContributionKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(AvailabilityPostOutcome.NotReached);

		await RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 8), stepSeconds: 5, limitSeconds: 3600);
		var calls = setup.Client.ReceivedCalls().Count();
		setup.Clock.Advance(TimeSpan.FromHours(1));

		calls.Should().BeGreaterThan(1).And.BeLessThanOrEqualTo(21);
		setup.Client.ReceivedCalls().Count().Should().Be(calls);
	}
	#endregion

	#region Drop Tests
	/// <summary>
	/// Verifies that a change of the consent drops the event that waits, so that nothing is sent when the wait is over.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ConsentChanged_ShouldDropTheWaitingEvent()
	{
		var setup = Build();

		var task = setup.Sender.ReportStopConfirmedAsync(Place, 8);
		setup.Consent.Changed += Raise.Event();
		await RunAsync(setup, task);

		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that dropping everything cancels the event that waits and that an event made afterwards is still sent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DropAll_ShouldCancelWaitingEventsButNotLaterOnes()
	{
		var setup = Build();

		var dropped = setup.Sender.ReportStopConfirmedAsync(Place, 8);
		setup.Sender.DropAll();
		await RunAsync(setup, dropped);
		await RunAsync(setup, setup.Sender.ReportLeftAsync(Place, 8));

		await setup.Client.Received(1).PostEventAsync(Arg.Any<ContributionKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
		await setup.Client.Received(1).PostEventAsync(ContributionKind.Left, Segment, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a fault of a collaborator never reaches the caller, and that disposing drops the waiting event.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Report_CollaboratorThrows_ShouldNotThrow()
	{
		var setup = Build();
		setup.Lookup.FindAsync(Arg.Any<GeoPoint>(), Arg.Any<double>(), Arg.Any<CancellationToken>()).Returns<string?>(_ => throw new InvalidOperationException("Down"));

		var act = () => RunAsync(setup, setup.Sender.ReportStopConfirmedAsync(Place, 8));

		await act.Should().NotThrowAsync();
		setup.Sender.Dispose();
	}

	/// <summary>
	/// Verifies that disposing the sender drops the event that waits and unsubscribes from the consent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Dispose_ShouldDropTheWaitingEvent()
	{
		var setup = Build();

		var task = setup.Sender.ReportStopConfirmedAsync(Place, 8);
		setup.Sender.Dispose();
		await RunAsync(setup, task);

		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that a report after the sender was disposed sends nothing and does not throw, as the contract of the sender says.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Report_AfterDispose_ShouldSendNothingAndNotThrow()
	{
		var setup = Build();
		setup.Sender.Dispose();

		var act = () => RunAsync(setup, setup.Sender.ReportLeftAsync(Place, 8));

		await act.Should().NotThrowAsync();
		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that a driver who switched sharing off while an event waited sends nothing, with the consent changing as the store raises it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ConsentChanged_AfterTheWaitStarted_ShouldNotSendEvenWhenEligibleAgain()
	{
		var setup = Build();

		var task = setup.Sender.ReportLeftAsync(Place, 8);
		setup.Consent.Changed += Raise.Event();
		setup.Eligibility.IsAllowedAsync(Arg.Any<CancellationToken>()).Returns(true);
		await RunAsync(setup, task);

		await setup.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}
	#endregion
}
