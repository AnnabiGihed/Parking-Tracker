using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Shared.Settings;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="LeftoverDataCleanup"/> (ADR-0043 section 6): the data that earlier releases kept on the phone is deleted
///              once, the device state (language, alerts, welcome, snooze) is left alone, a failed deletion is tried again at the next start
///              and a phone that was cleaned does no further work.
/// </summary>
public sealed class LeftoverDataCleanupTests
{
	#region Test Infrastructure
	/// <summary>
	/// The platform data, which deletes everything until a test says otherwise.
	/// </summary>
	private readonly ILeftoverPlatformData platform = Substitute.For<ILeftoverPlatformData>();

	/// <summary>
	/// The secure storage that held the card of the earlier versions.
	/// </summary>
	private readonly InMemoryKeyValueStorage secure = new();

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly InMemoryKeyValueStorage plain = new();

	/// <summary>
	/// Builds the cleanup over the doubles of this class.
	/// </summary>
	/// <returns>The cleanup.</returns>
	private LeftoverDataCleanup Create()
	{
		platform.RemoveAsync(Arg.Any<CancellationToken>()).Returns(true);
		return new LeftoverDataCleanup(platform, secure, plain, NullLogger<LeftoverDataCleanup>.Instance);
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the old keys and the platform data go and the device state stays, and that the success is recorded.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunAsync_WithLeftovers_ShouldDeleteThemKeepTheDeviceStateAndRecordIt()
	{
		secure.Values[LeftoverDataCleanup.SecureCardKey] = "{}";
		foreach (var key in LeftoverDataCleanup.PreferenceKeys)
		{
			plain.Values[key] = "x";
		}

		plain.Values[LeftoverDataCleanup.MoveMarkerKey] = "owner:deleted";

		plain.Values[SettingsJson.LanguageKey] = "fr";
		plain.Values[SettingsJson.AlertsKey] = "true";
		var cleanup = Create();

		var done = await cleanup.RunAsync();

		done.Should().BeTrue();
		await platform.Received(1).RemoveAsync(Arg.Any<CancellationToken>());
		secure.Values.Should().BeEmpty();
		plain.Values.Keys.Should().BeEquivalentTo(SettingsJson.LanguageKey, SettingsJson.AlertsKey, LeftoverDataCleanup.MarkerKey);
	}

	/// <summary>
	/// Verifies that a phone that was cleaned does no further work.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunAsync_AfterItSucceeded_ShouldDoNothing()
	{
		plain.Values[LeftoverDataCleanup.MoveMarkerKey] = "owner:deleted";
		var cleanup = Create();
		await cleanup.RunAsync();

		var done = await cleanup.RunAsync();

		done.Should().BeTrue();
		await platform.Received(1).RemoveAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed deletion keeps the old keys and the marker absent, so that the next start tries again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunAsync_WhenAFileCannotBeDeleted_ShouldRecordNothingAndTryAgainAtTheNextStart()
	{
		plain.Values["pt.card"] = "x";
		plain.Values[LeftoverDataCleanup.MoveMarkerKey] = "owner:deleted";
		var cleanup = Create();
		platform.RemoveAsync(Arg.Any<CancellationToken>()).Returns(false, true);

		var first = await cleanup.RunAsync();
		var afterFailure = plain.Values.Keys.ToArray();
		var second = await cleanup.RunAsync();

		first.Should().BeFalse();
		afterFailure.Should().BeEquivalentTo("pt.card", LeftoverDataCleanup.MoveMarkerKey);
		second.Should().BeTrue();
		plain.Values.Keys.Should().Equal(LeftoverDataCleanup.MarkerKey);
	}

	/// <summary>
	/// Verifies that a start killed after the done marker was written and before the move marker was deleted finishes at the next start.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunAsync_AfterAKillBetweenTheMarkerAndTheLastDeletion_ShouldDeleteTheMoveMarker()
	{
		plain.Values[LeftoverDataCleanup.MarkerKey] = "true";
		plain.Values[LeftoverDataCleanup.MoveMarkerKey] = "owner:deleted";
		var cleanup = Create();

		var done = await cleanup.RunAsync();

		done.Should().BeTrue();
		plain.Values.Keys.Should().Equal(LeftoverDataCleanup.MarkerKey);
		await platform.DidNotReceive().RemoveAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that nothing is deleted and no marker is written while the move to the server is not recorded (or is recorded as not finished),
	/// so that an older build can still recover the data and a later start cleans up once the move ran.
	/// </summary>
	/// <param name="move">The value of the move marker, or <see langword="null"/> when it is absent.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("owner:moved")]
	public async Task RunAsync_WithoutTheRecordedMove_ShouldKeepEverythingAndWriteNoMarker(string? move)
	{
		secure.Values[LeftoverDataCleanup.SecureCardKey] = "{}";
		plain.Values["pt.card"] = "x";
		if (move is not null)
		{
			plain.Values[LeftoverDataCleanup.MoveMarkerKey] = move;
		}

		var cleanup = Create();

		var done = await cleanup.RunAsync();

		done.Should().BeFalse();
		await platform.DidNotReceive().RemoveAsync(Arg.Any<CancellationToken>());
		secure.Values.Should().ContainKey(LeftoverDataCleanup.SecureCardKey);
		plain.Values.Should().ContainKey("pt.card").And.NotContainKey(LeftoverDataCleanup.MarkerKey);
	}

	/// <summary>
	/// Verifies that an unexpected failure is logged and reported as not done, with no marker, instead of crashing the start.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RunAsync_WhenTheDeletionThrows_ShouldReturnFalseAndWriteNoMarker()
	{
		plain.Values[LeftoverDataCleanup.MoveMarkerKey] = "owner:deleted";
		var cleanup = Create();
		platform.RemoveAsync(Arg.Any<CancellationToken>()).Returns<Task<bool>>(_ => throw new InvalidOperationException("keystore"));

		var done = await cleanup.RunAsync();

		done.Should().BeFalse();
		plain.Values.Should().NotContainKey(LeftoverDataCleanup.MarkerKey);
	}

	/// <summary>
	/// Verifies that the keys the device state uses are never in the list of keys to delete.
	/// </summary>
	[Fact]
	public void PreferenceKeys_ShouldNotContainTheDeviceState()
	{
		LeftoverDataCleanup.PreferenceKeys.Should().NotContain([SettingsJson.LanguageKey, SettingsJson.AlertsKey, SettingsJson.PermissionSnoozeKey, SettingsJson.WelcomeSeenKey]);
	}

	/// <summary>
	/// Verifies that a missing argument is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithAMissingArgument_ShouldThrow()
	{
		var noPlatform = () => new LeftoverDataCleanup(null!, secure, plain, NullLogger<LeftoverDataCleanup>.Instance); // null on purpose: proves the guard clause rejects it
		var noSecure = () => new LeftoverDataCleanup(platform, null!, plain, NullLogger<LeftoverDataCleanup>.Instance); // null on purpose: proves the guard clause rejects it
		var noPlain = () => new LeftoverDataCleanup(platform, secure, null!, NullLogger<LeftoverDataCleanup>.Instance); // null on purpose: proves the guard clause rejects it
		var noLogger = () => new LeftoverDataCleanup(platform, secure, plain, null!); // null on purpose: proves the guard clause rejects it

		noPlatform.Should().Throw<ArgumentNullException>();
		noSecure.Should().Throw<ArgumentNullException>();
		noPlain.Should().Throw<ArgumentNullException>();
		noLogger.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
