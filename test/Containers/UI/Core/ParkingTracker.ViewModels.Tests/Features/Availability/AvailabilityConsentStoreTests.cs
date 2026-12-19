using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilityConsentStore"/>: the consent is read from the preferences of the account, kept in
///              memory only, saved with the notice version, never changed by a failed save, and forgotten when the account changes.
/// </summary>
public sealed class AvailabilityConsentStoreTests
{
	#region Test Infrastructure
	/// <summary>
	/// The preferences endpoint the store reads and writes.
	/// </summary>
	private readonly IPreferencesClient preferences = Substitute.For<IPreferencesClient>();

	/// <summary>
	/// The notice that tells the store to forget the account.
	/// </summary>
	private readonly AccountDataResetNotice reset = new();
	#endregion

	#region IsOnAsync Tests
	/// <summary>
	/// Verifies that the consent is read once and then served from memory.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsOn_SecondCall_ShouldUseTheValueInMemory()
	{
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, ShareAvailability: true, AvailabilityNoticeVersion: "2026-12-19")));
		using var store = new AvailabilityConsentStore(preferences, reset);

		(await store.IsOnAsync()).Should().BeTrue();
		(await store.IsOnAsync()).Should().BeTrue();

		await preferences.Received(1).GetAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a server that sends no consent field, an older server, means off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsOn_OlderServerWithoutTheFields_ShouldBeOff()
	{
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument("en")));
		using var store = new AvailabilityConsentStore(preferences, reset);

		(await store.IsOnAsync()).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a read that fails counts as off, so that nothing is sent on a guess.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task IsOn_ReadFails_ShouldBeOff()
	{
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<PreferencesDocument>(new Error("x", "y")));
		using var store = new AvailabilityConsentStore(preferences, reset);

		(await store.IsOnAsync()).Should().BeFalse();
	}
	#endregion

	#region Generation Tests
	/// <summary>
	/// Verifies that a read that started before a reset does not bring back the consent of the account that left.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_StartedBeforeAReset_ShouldNotOverwriteTheReset()
	{
		var slow = new TaskCompletionSource<Result<PreferencesDocument>>();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(slow.Task);
		using var store = new AvailabilityConsentStore(preferences, reset);

		var reading = store.RefreshAsync();
		reset.Raise();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, ShareAvailability: false)));
		slow.SetResult(Result.Success(new PreferencesDocument(null, ShareAvailability: true, AvailabilityNoticeVersion: "2026-12-19")));
		var answer = await reading;

		answer.Value.IsOn.Should().BeFalse();
		(await store.IsOnAsync()).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a read that started before a newer choice does not overwrite the choice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_StartedBeforeANewerChoice_ShouldNotOverwriteIt()
	{
		var slow = new TaskCompletionSource<Result<PreferencesDocument>>();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(slow.Task);
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		using var store = new AvailabilityConsentStore(preferences, reset);

		var reading = store.RefreshAsync();
		await store.SetAsync(true);
		slow.SetResult(Result.Success(new PreferencesDocument(null, ShareAvailability: false)));
		await reading;

		(await store.IsOnAsync()).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a failed refresh is a failure and keeps what was known.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_ReadFails_ShouldFailAndKeepTheKnownValue()
	{
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(
			Result.Success(new PreferencesDocument(null, ShareAvailability: true, AvailabilityNoticeVersion: "2026-12-19")),
			Result.Failure<PreferencesDocument>(new Error("x", "y")));
		using var store = new AvailabilityConsentStore(preferences, reset);
		await store.RefreshAsync();

		var second = await store.RefreshAsync();

		second.IsFailure.Should().BeTrue();
		(await store.IsOnAsync()).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that switching off takes effect, and tells the sender, before the save is awaited, and that a failed save leaves it stopped.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Set_Withdrawal_ShouldStopAtOnceBeforeTheSaveIsAwaited()
	{
		var save = new TaskCompletionSource<Result>();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, ShareAvailability: true, AvailabilityNoticeVersion: "2026-12-19")));
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(save.Task);
		using var store = new AvailabilityConsentStore(preferences, reset);
		await store.IsOnAsync();
		var raised = 0;
		store.Changed += (_, _) => raised++;

		var saving = store.SetAsync(false);

		raised.Should().Be(1);
		(await store.IsOnAsync()).Should().BeFalse();
		save.SetResult(Result.Failure(new Error("x", "y")));
		(await saving).IsFailure.Should().BeTrue();
		(await store.IsOnAsync()).Should().BeFalse();
	}
	#endregion

	#region SetAsync Tests
	/// <summary>
	/// Verifies that switching on sends the flag with the version of the notice and raises the change, and switching off sends no version.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Set_OnThenOff_ShouldSaveTheFlagAndRaiseChanged()
	{
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		using var store = new AvailabilityConsentStore(preferences, reset);
		var raised = 0;
		store.Changed += (_, _) => raised++;

		await store.SetAsync(true);
		await store.SetAsync(false);

		await preferences.Received(1).SaveAsync(Arg.Is<PreferencesDocument>(d => d.ShareAvailability == true && d.AvailabilityNoticeVersion == AvailabilityRules.NoticeVersion && d.Language == null), Arg.Any<CancellationToken>());
		await preferences.Received(1).SaveAsync(Arg.Is<PreferencesDocument>(d => d.ShareAvailability == false && d.AvailabilityNoticeVersion == null), Arg.Any<CancellationToken>());
		raised.Should().Be(2);
		(await store.IsOnAsync()).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a failed save keeps the value that was known and raises nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Set_SaveFails_ShouldKeepTheKnownValue()
	{
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, ShareAvailability: false)));
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));
		using var store = new AvailabilityConsentStore(preferences, reset);
		await store.IsOnAsync();
		var raised = 0;
		store.Changed += (_, _) => raised++;

		var result = await store.SetAsync(true);

		result.IsFailure.Should().BeTrue();
		raised.Should().Be(0);
		(await store.IsOnAsync()).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a sign-out or an account change forgets the value and tells the sender to drop what waits.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Reset_ShouldForgetTheValueAndRaiseChanged()
	{
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null, ShareAvailability: true, AvailabilityNoticeVersion: "2026-12-19")));
		using var store = new AvailabilityConsentStore(preferences, reset);
		await store.IsOnAsync();
		var raised = 0;
		store.Changed += (_, _) => raised++;

		reset.Raise();
		await store.IsOnAsync();

		raised.Should().Be(1);
		await preferences.Received(2).GetAsync(Arg.Any<CancellationToken>());
	}
	#endregion
}
