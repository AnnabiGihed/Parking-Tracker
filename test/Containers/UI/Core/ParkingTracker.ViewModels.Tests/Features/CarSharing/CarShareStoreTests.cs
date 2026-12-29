using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.ViewModels.Features.CarSharing;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests when the side of the shared car is asked and when an answer is kept (ADR-0058).
/// </summary>
public sealed class CarShareStoreTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The scripted port of the shared car.
	/// </summary>
	private readonly ICarShareClient client = Substitute.For<ICarShareClient>();

	/// <summary>
	/// The client configuration.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// Tells when the account leaves.
	/// </summary>
	private readonly AccountDataResetNotice notice = new();

	/// <summary>
	/// The store under test.
	/// </summary>
	private readonly CarShareStore store;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareStoreTests"/> class.
	/// </summary>
	public CarShareStoreTests()
	{
		config.Current.Returns(ClientConfigSnapshot.Default);
		client.GetAsync(Arg.Any<CancellationToken>()).Returns(new CarShareStatus(CarShareRole.None, null, null));
		store = new CarShareStore(client, config, clock, notice);
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that nothing is asked while the server does not offer sharing and no share is known.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Refresh_SwitchedOffAndNoShare_ShouldAskNothing()
	{
		_ = await store.RefreshAsync(force: true);

		store.IsSharingPossible.Should().BeFalse();
		await client.DidNotReceiveWithAnyArgs().GetAsync();
	}

	/// <summary>
	/// Verifies that what the server offers is fresh for five minutes after it was read, and never before.
	/// </summary>
	[Fact]
	public void IsOfferFresh_ShouldEndFiveMinutesAfterTheRead()
	{
		config.IsLoaded.Returns(true);
		store.IsOfferFresh.Should().BeFalse();

		config.Changed += Raise.Event<EventHandler>(config, EventArgs.Empty);
		store.IsOfferFresh.Should().BeTrue();
		clock.Advance(CarShareStore.OfferFreshFor);

		store.IsOfferFresh.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a refused change reads the side also while the phone believes that sharing is not offered.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Confirm_SwitchedOffAndNoShare_ShouldAsk()
	{
		client.GetAsync(Arg.Any<CancellationToken>()).Returns(new CarShareStatus(CarShareRole.Member, null, null));

		_ = await store.ConfirmAsync();

		store.IsShared.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a known share is still read after sharing is switched off.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Refresh_SwitchedOffWithAShare_ShouldStillAsk()
	{
		store.Apply(new CarShareStatus(CarShareRole.Member, null, null));

		_ = await store.RefreshAsync(force: true);

		await client.ReceivedWithAnyArgs(1).GetAsync();
		store.IsSharingPossible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a status is fresh for 30 seconds.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Refresh_Twice_ShouldAskAgainAfter30Seconds()
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { CarSharing = true });

		_ = await store.RefreshAsync();
		clock.Advance(TimeSpan.FromSeconds(29));
		_ = await store.RefreshAsync();
		clock.Advance(TimeSpan.FromSeconds(2));
		_ = await store.RefreshAsync();

		await client.ReceivedWithAnyArgs(2).GetAsync();
	}

	/// <summary>
	/// Verifies that only a change that gives the account another car is told as one, also for another share joined the same day.
	/// </summary>
	/// <param name="former">The former side.</param>
	/// <param name="formerKey">The former share.</param>
	/// <param name="role">The new side.</param>
	/// <param name="key">The new share.</param>
	/// <param name="swapped">Whether the car is another.</param>
	[Theory]
	[InlineData(CarShareRole.None, null, CarShareRole.Owner, "a", false)]
	[InlineData(CarShareRole.Owner, "a", CarShareRole.None, null, false)]
	[InlineData(CarShareRole.Owner, "a", CarShareRole.Owner, "b", false)]
	[InlineData(CarShareRole.None, null, CarShareRole.Member, "a", true)]
	[InlineData(CarShareRole.Member, "a", CarShareRole.None, null, true)]
	[InlineData(CarShareRole.Member, "a", CarShareRole.Member, "b", true)]
	[InlineData(CarShareRole.Member, "a", CarShareRole.Member, "a", false)]
	public void Apply_AfterAKnownStatus_ShouldTellASwapOfTheCarOnly(CarShareRole former, string? formerKey, CarShareRole role, string? key, bool swapped)
	{
		var day = new DateOnly(2026, 12, 11);
		store.Apply(new CarShareStatus(former, day, null, formerKey));
		var told = 0;
		store.RoleChanging += (_, _) => told++;

		store.Apply(new CarShareStatus(role, day, null, key));

		told.Should().Be(swapped ? 1 : 0);
	}

	/// <summary>
	/// Verifies that an answer for an account that left is not kept.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Refresh_AnsweredAfterSignOut_ShouldBeIgnored()
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { CarSharing = true });
		var answer = new TaskCompletionSource<Result<CarShareStatus>>();
		client.GetAsync(Arg.Any<CancellationToken>()).Returns(answer.Task);
		var reading = store.RefreshAsync();

		notice.Raise();
		answer.SetResult(new CarShareStatus(CarShareRole.Member, null, null));

		(await reading).IsFailure.Should().BeTrue();
		store.Current.Should().BeNull();
	}

	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		store.Dispose();
		GC.SuppressFinalize(this);
	}
	#endregion
}
