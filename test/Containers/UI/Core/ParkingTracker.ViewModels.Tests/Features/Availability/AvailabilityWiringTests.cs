using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Wiring test of the real consent store and the real sender: a sign-out or an account change (the reset notice) and a withdrawal
///              of the consent drop the event that waits, so that nothing of the previous account is sent after the wait.
/// </summary>
public sealed class AvailabilityWiringTests
{
	#region Test Infrastructure
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Everything the sender needs, built from the real consent store.
	/// </summary>
	/// <param name="Sender">The sender.</param>
	/// <param name="Reset">The notice of an account change.</param>
	/// <param name="Consent">The real consent store.</param>
	/// <param name="Client">The event client substitute.</param>
	/// <param name="Clock">The fake clock.</param>
	private sealed record Rig(AvailabilitySender Sender, AccountDataResetNotice Reset, AvailabilityConsentStore Consent, IAvailabilityEventClient Client, FakeTimeProvider Clock);

	/// <summary>
	/// Builds the rig with a consent that is on and every other condition met.
	/// </summary>
	/// <returns>The rig.</returns>
	private static Rig Build()
	{
		var preferences = Substitute.For<IPreferencesClient>();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, ShareAvailability: true, AvailabilityNoticeVersion: AvailabilityRules.NoticeVersion)));
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		var reset = new AccountDataResetNotice();
		var consent = new AvailabilityConsentStore(preferences, reset);
		var eligibility = Substitute.For<IAvailabilityEligibility>();
		eligibility.IsAllowedAsync(Arg.Any<CancellationToken>()).Returns(true);
		var lookup = Substitute.For<ISegmentLookup>();
		lookup.FindAsync(Arg.Any<GeoPoint>(), Arg.Any<double>(), Arg.Any<CancellationToken>()).Returns("0123456789abcdef");
		var client = Substitute.For<IAvailabilityEventClient>();
		client.PostEventAsync(Arg.Any<ContributionKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(AvailabilityPostOutcome.Accepted);
		var random = Substitute.For<IRandomSource>();
		random.Between(Arg.Any<int>(), Arg.Any<int>()).Returns(40);
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
		return new Rig(new AvailabilitySender(eligibility, lookup, client, random, clock, consent), reset, consent, client, clock);
	}
	#endregion

	#region Wiring Tests
	/// <summary>
	/// Verifies that an account change drops the event that waits, through the real store.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AccountReset_WhileAnEventWaits_ShouldSendNothing()
	{
		var rig = Build();

		var task = rig.Sender.ReportLeftAsync(new GeoPoint(50.8265, 4.3650), 8);
		rig.Reset.Raise();
		rig.Clock.Advance(TimeSpan.FromSeconds(200));
		await task;

		await rig.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that a withdrawal drops the event that waits, even before the save of the withdrawal is answered.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Withdrawal_WhileAnEventWaits_ShouldSendNothing()
	{
		var rig = Build();

		var task = rig.Sender.ReportLeftAsync(new GeoPoint(50.8265, 4.3650), 8);
		await rig.Consent.SetAsync(false);
		rig.Clock.Advance(TimeSpan.FromSeconds(200));
		await task;

		await rig.Client.DidNotReceiveWithAnyArgs().PostEventAsync(default, default!, default);
	}

	/// <summary>
	/// Verifies that without a reset or a withdrawal the same event is sent after the wait, so the two tests above prove the drop.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Event_WithoutAResetOrWithdrawal_ShouldBeSentAfterTheWait()
	{
		var rig = Build();

		var task = rig.Sender.ReportLeftAsync(new GeoPoint(50.8265, 4.3650), 8);
		rig.Clock.Advance(TimeSpan.FromSeconds(200));
		await task;

		await rig.Client.Received(1).PostEventAsync(ContributionKind.Left, "0123456789abcdef", Arg.Any<CancellationToken>());
	}
	#endregion
}
