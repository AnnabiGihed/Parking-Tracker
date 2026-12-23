using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using ParkingTracker.ViewModels.Features.OccupiedSpaces;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="OccupiedSpaceConsentStore"/>: only an answer of the server makes the consent known, a failed withdrawal
///              never looks like "off", and nothing of the previous account survives a reset.
/// </summary>
public sealed class OccupiedSpaceConsentStoreTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The preferences endpoint of the account.
	/// </summary>
	private readonly IPreferencesClient preferences = Substitute.For<IPreferencesClient>();

	/// <summary>
	/// The notice of an account change.
	/// </summary>
	private readonly AccountDataResetNotice reset = new();

	/// <summary>
	/// The store under test.
	/// </summary>
	private readonly OccupiedSpaceConsentStore store;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceConsentStoreTests"/> class with a server that stores every write.
	/// </summary>
	public OccupiedSpaceConsentStoreTests()
	{
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(null)));
		store = new OccupiedSpaceConsentStore(preferences, reset);
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the consent is unknown at first, and off for a server that does not know the field.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Refresh_ServerWithoutTheField_ShouldBeOff()
	{
		store.IsOn.Should().BeNull();

		(await store.RefreshAsync()).IsSuccess.Should().BeTrue();

		store.IsOn.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that giving the consent sends the version of the notice and touches no other preference.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Give_ShouldSendTheNoticeVersionOnly()
	{
		await store.GiveAsync();

		await preferences.Received(1).SaveAsync(new PreferencesDocument(null, ShareOccupiedSpace: true, OccupiedSpaceNoticeVersion: OccupiedSpaceRules.NoticeVersion), Arg.Any<CancellationToken>());
		store.IsOn.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a withdrawal the server did not store leaves the consent on, because others may still see the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Withdraw_SaveFails_ShouldStayOn()
	{
		await store.GiveAsync();
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));

		(await store.WithdrawAsync()).IsFailure.Should().BeTrue();

		store.IsOn.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a consent whose answer was lost is unknown and not off, because the server may have stored it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Give_SaveFails_ShouldBeUnknown()
	{
		await store.RefreshAsync();
		preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));

		(await store.GiveAsync()).IsFailure.Should().BeTrue();

		store.IsOn.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a withdrawal is sent also while the phone believes the consent is off, because another phone may have given it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Withdraw_KnownOff_ShouldStillCallTheServer()
	{
		await store.WithdrawAsync();
		await store.WithdrawAsync();

		await preferences.Received(2).SaveAsync(new PreferencesDocument(null, ShareOccupiedSpace: false), Arg.Any<CancellationToken>());
		store.IsOn.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an account change forgets the consent, and that a read of the previous account which answers late is dropped.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Reset_WhileAReadRuns_ShouldForgetAndDropTheAnswer()
	{
		var answer = new TaskCompletionSource<Result<PreferencesDocument>>();
		preferences.GetAsync(Arg.Any<CancellationToken>()).Returns(answer.Task);
		var changes = 0;
		store.Changed += (_, _) => changes++;

		var read = store.RefreshAsync();
		reset.Raise();
		answer.SetResult(Result.Success(new PreferencesDocument(null, ShareOccupiedSpace: true)));
		await read;

		store.IsOn.Should().BeNull();
		changes.Should().Be(1);
	}
	#endregion

	#region IDisposable Implementation
	/// <summary>
	/// Disposes the store.
	/// </summary>
	public void Dispose()
	{
		store.Dispose();
	}
	#endregion
}
