using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;

namespace ParkingTracker.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilityEligibility"/>: sharing is allowed only when the server offers it, parking alerts are
///              on, the consent is on and the driver is signed in, each condition alone refuses, the cheap local switches and the consent
///              are asked first so that a driver who does not share causes no load, and the client configuration is loaded when none is
///              loaded or the loaded one did not offer sharing, within a time limit, where a failure means "not eligible".
/// </summary>
public sealed class AvailabilityEligibilityTests
{
	#region Test Infrastructure
	/// <summary>
	/// The client configuration, whose answer a test chooses.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The consent of the account.
	/// </summary>
	private readonly IAvailabilityConsent consent = Substitute.For<IAvailabilityConsent>();

	/// <summary>
	/// The saved settings, which hold the alerts switch.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The session.
	/// </summary>
	private readonly ISessionClient session = Substitute.For<ISessionClient>();

	/// <summary>
	/// The fake clock of the time limit.
	/// </summary>
	private readonly FakeTimeProvider clock = new();

	/// <summary>
	/// Builds the check with the conditions as given; the configuration is loaded.
	/// </summary>
	/// <param name="offered">Whether the server offers sharing.</param>
	/// <param name="alerts">Whether parking alerts are on.</param>
	/// <param name="consented">Whether the driver agreed.</param>
	/// <param name="signedIn">Whether the driver is signed in.</param>
	/// <returns>The check.</returns>
	private AvailabilityEligibility Build(bool offered, bool alerts, bool consented, bool signedIn)
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { Availability = offered });
		config.IsLoaded.Returns(true);
		consent.IsOnAsync(Arg.Any<CancellationToken>()).Returns(consented);
		settings.GetAlertsEnabledAsync().Returns(alerts);
		session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(signedIn);
		return new AvailabilityEligibility(config, consent, settings, session, clock);
	}
	#endregion

	#region IsAllowedAsync Tests
	/// <summary>
	/// Verifies that every condition met allows sharing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsAllowed_EveryConditionMet_ShouldAllow()
	{
		var eligibility = Build(offered: true, alerts: true, consented: true, signedIn: true);

		(await eligibility.IsAllowedAsync()).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that each condition on its own, when it does not hold, refuses.
	/// </summary>
	/// <param name="offered">Whether the server offers sharing.</param>
	/// <param name="alerts">Whether parking alerts are on.</param>
	/// <param name="consented">Whether the driver agreed.</param>
	/// <param name="signedIn">Whether the driver is signed in.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false, true, true, true)]
	[InlineData(true, false, true, true)]
	[InlineData(true, true, false, true)]
	[InlineData(true, true, true, false)]
	public async Task IsAllowed_OneConditionMissing_ShouldRefuse(bool offered, bool alerts, bool consented, bool signedIn)
	{
		var eligibility = Build(offered, alerts, consented, signedIn);

		(await eligibility.IsAllowedAsync()).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that with the alerts off nothing else is asked: no session read, no configuration load, no consent read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsAllowed_AlertsOff_ShouldAskNothingElse()
	{
		var eligibility = Build(offered: true, alerts: false, consented: true, signedIn: true);

		await eligibility.IsAllowedAsync();

		await session.DidNotReceiveWithAnyArgs().IsSignedInAsync(default);
		await config.DidNotReceiveWithAnyArgs().RefreshAsync(default);
		await consent.DidNotReceiveWithAnyArgs().IsOnAsync(default);
	}

	/// <summary>
	/// Verifies that a driver who is not signed in causes no configuration load and no consent read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsAllowed_NotSignedIn_ShouldNotLoadTheConfigurationNorReadTheConsent()
	{
		var eligibility = Build(offered: true, alerts: true, consented: true, signedIn: false);
		config.IsLoaded.Returns(false);

		await eligibility.IsAllowedAsync();

		await config.DidNotReceiveWithAnyArgs().RefreshAsync(default);
		await consent.DidNotReceiveWithAnyArgs().IsOnAsync(default);
	}

	/// <summary>
	/// Verifies that a driver who does not share causes no load of the configuration, even when the last one did not offer sharing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsAllowed_NoConsent_ShouldNotLoadTheConfiguration()
	{
		var eligibility = Build(offered: false, alerts: true, consented: false, signedIn: true);

		await eligibility.IsAllowedAsync();

		await config.DidNotReceiveWithAnyArgs().RefreshAsync(default);
	}
	#endregion

	#region Background Start Tests
	/// <summary>
	/// Verifies that starting from the default configuration of a run without a screen loads the configuration once, and allows when the server
	/// then says that it offers the feature.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsAllowed_DefaultConfigurationThenServerOffers_ShouldLoadOnceAndAllow()
	{
		var eligibility = Build(offered: false, alerts: true, consented: true, signedIn: true);
		config.IsLoaded.Returns(false, true);
		config.RefreshAsync(Arg.Any<CancellationToken>()).Returns(_ =>
		{
			config.Current.Returns(ClientConfigSnapshot.Default with { Availability = true });
			return Task.CompletedTask;
		});

		var allowed = await eligibility.IsAllowedAsync();

		allowed.Should().BeTrue();
		await config.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a loaded configuration that did not offer sharing is loaded again, so that a service that runs for days notices that the
	/// server switched it on.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsAllowed_LoadedWhileOffThenServerOffers_ShouldLoadAgainAndAllow()
	{
		var eligibility = Build(offered: false, alerts: true, consented: true, signedIn: true);
		config.RefreshAsync(Arg.Any<CancellationToken>()).Returns(_ =>
		{
			config.Current.Returns(ClientConfigSnapshot.Default with { Availability = true });
			return Task.CompletedTask;
		});

		(await eligibility.IsAllowedAsync()).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a configuration that stays unloaded after the refresh, or whose refresh throws, means not eligible.
	/// </summary>
	/// <param name="throws">Whether the refresh throws; otherwise it returns without loading.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task IsAllowed_ConfigurationCannotBeLoaded_ShouldRefuse(bool throws)
	{
		var eligibility = Build(offered: true, alerts: true, consented: true, signedIn: true);
		config.IsLoaded.Returns(false);
		config.RefreshAsync(Arg.Any<CancellationToken>()).Returns(_ => throws ? Task.FromException(new InvalidOperationException("Down")) : Task.CompletedTask);

		(await eligibility.IsAllowedAsync()).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a refresh that never answers is cut at the time limit, with no real wait.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsAllowed_ConfigurationLoadHangs_ShouldRefuseAtTheLimit()
	{
		var eligibility = Build(offered: true, alerts: true, consented: true, signedIn: true);
		config.IsLoaded.Returns(false);
		config.RefreshAsync(Arg.Any<CancellationToken>()).Returns(call => Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>()));

		var allowing = eligibility.IsAllowedAsync();
		clock.Advance(AvailabilityRules.ConfigurationLoadLimit);

		(await allowing).Should().BeFalse();
	}
	#endregion
}
