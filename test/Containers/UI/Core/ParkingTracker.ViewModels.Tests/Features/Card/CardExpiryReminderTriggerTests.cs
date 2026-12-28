using NSubstitute;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Card;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the moments at which the view models plan or remove the card expiry reminders, and of the request
///              for the permission to notify after a card is saved.
/// </summary>
public sealed class CardExpiryReminderTriggerTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The view models over substitutes.
	/// </summary>
	private readonly UiFixture ui = new();
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that opening the app, or coming back to it, refreshes the reminders.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LoadAsync_ShouldRefresh()
	{
		await ui.Car.LoadAsync();

		await ui.CardReminders.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the return of the network refreshes the reminders.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleNetworkReturnedAsync_ShouldRefresh()
	{
		await ui.Car.HandleNetworkReturnedAsync();

		await ui.CardReminders.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a saved card refreshes the reminders and that the permission is asked only when one is still ahead.
	/// </summary>
	/// <param name="daysLeft">Days until the last valid day, or <see langword="null"/> for a card without end date.</param>
	/// <param name="asks">Whether the permission is asked.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(100, true)]
	[InlineData(-1, false)]
	[InlineData(null, false)]
	public async Task AnnounceSavedCardAsync_ShouldRefreshAndAskOnlyWithAReminderAhead(int? daysLeft, bool asks)
	{
		var today = DateOnly.FromDateTime(UiFixture.Start.UtcDateTime);
		var validTo = daysLeft is { } days ? today.AddDays(days) : (DateOnly?)null;
		ui.Settings.GetCardAsync().Returns(new ParkingCard("bruxelles", null, new CardPeriod(null, validTo), [], [], []));

		await ui.Card.AnnounceSavedCardAsync(first: false);

		await ui.CardReminders.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
		await ui.Notifier.Received(asks ? 1 : 0).RequestPermissionAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a sign-out removes the reminders before the screens read the data again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ForgetAccountAsync_ShouldCancelBeforeReloading()
	{
		await ui.Reset.ForgetAccountAsync();

		Received.InOrder(() =>
		{
			_ = ui.CardReminders.CancelAsync(Arg.Any<CancellationToken>());
			_ = ui.CardReminders.RefreshAsync(Arg.Any<CancellationToken>());
		});
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose() => ui.Dispose();
	#endregion
}
