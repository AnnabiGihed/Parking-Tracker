using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.AddressSearch.Queries.SuggestAddresses;
using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.Shared;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AddressSuggester"/>: a cancel, a newer text or a disposal that comes before the delivery of an
///              answer drops that answer, and a disposed suggester arms no timer.
/// </summary>
public sealed class AddressSuggesterTests
{
	#region Static Instances
	/// <summary>
	/// A suggestion to deliver.
	/// </summary>
	private static readonly AddressMatch Suggestion = new(new GeoPoint(50.85, 4.35), "Rue Neuve 1");
	#endregion

	#region Delivery Tests
	/// <summary>
	/// Verifies that an answer that completes after a cancel is not delivered.
	/// </summary>
	[Fact]
	public void Cancel_BeforeTheAnswerIsDelivered_ShouldDropTheAnswer()
	{
		var (suggester, clock, pending, delivered) = Arrange();
		suggester.TextChanged("Rue Neuve");
		clock.Advance(AddressSuggester.Debounce);

		suggester.Cancel();
		pending.SetResult(Result.Success(new SuggestAddressesResponse([Suggestion])));

		delivered.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an answer that completes while no cancel came is delivered once.
	/// </summary>
	[Fact]
	public void Answer_WithoutCancel_ShouldBeDeliveredOnce()
	{
		var (suggester, clock, pending, delivered) = Arrange();
		suggester.TextChanged("Rue Neuve");
		clock.Advance(AddressSuggester.Debounce);

		pending.SetResult(Result.Success(new SuggestAddressesResponse([Suggestion])));

		// The continuation usually runs inline, but the runtime does not promise it.
		SpinWait.SpinUntil(() => delivered.Count > 0, TimeSpan.FromSeconds(5));
		delivered.Should().ContainSingle().Which.Should().Equal(Suggestion);
	}

	/// <summary>
	/// Verifies that an answer of an older text is dropped when a newer text came.
	/// </summary>
	[Fact]
	public void TextChanged_BeforeTheAnswerIsDelivered_ShouldDropTheOlderAnswer()
	{
		var (suggester, clock, pending, delivered) = Arrange();
		suggester.TextChanged("Rue Neuve");
		clock.Advance(AddressSuggester.Debounce);

		suggester.TextChanged("Rue Neuve 12");
		pending.SetResult(Result.Success(new SuggestAddressesResponse([Suggestion])));

		delivered.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an answer that completes after the disposal is not delivered.
	/// </summary>
	[Fact]
	public void Dispose_BeforeTheAnswerIsDelivered_ShouldDropTheAnswer()
	{
		var (suggester, clock, pending, delivered) = Arrange();
		suggester.TextChanged("Rue Neuve");
		clock.Advance(AddressSuggester.Debounce);

		suggester.Dispose();
		pending.SetResult(Result.Success(new SuggestAddressesResponse([Suggestion])));

		delivered.Should().BeEmpty();
	}
	#endregion

	#region Disposal Tests
	/// <summary>
	/// Verifies that a disposed suggester arms no timer, so that no request is ever sent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task TextChanged_AfterDispose_ShouldArmNoTimer()
	{
		var sender = Substitute.For<ISender>();
		var clock = new FakeTimeProvider();
		var suggester = new AddressSuggester(sender, clock, _ => { });
		suggester.Dispose();

		suggester.TextChanged("Rue Neuve");
		clock.Advance(TimeSpan.FromSeconds(2));

		await sender.DidNotReceive().Send(Arg.Any<SuggestAddressesQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Constructor Tests
	/// <summary>
	/// Verifies that a missing argument is refused.
	/// </summary>
	[Fact]
	public void Constructor_NullArgument_ShouldThrow()
	{
		var sender = Substitute.For<ISender>();
		var noSender = () => new AddressSuggester(null!, TimeProvider.System, _ => { }); // null on purpose: proves the guard clause rejects it
		var noClock = () => new AddressSuggester(sender, null!, _ => { }); // null on purpose: proves the guard clause rejects it
		var noCallback = () => new AddressSuggester(sender, TimeProvider.System, null!); // null on purpose: proves the guard clause rejects it

		noSender.Should().Throw<ArgumentNullException>();
		noClock.Should().Throw<ArgumentNullException>();
		noCallback.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a suggester whose request stays pending until the test completes it.
	/// </summary>
	/// <returns>The suggester, its clock, the answer to complete and the list of deliveries.</returns>
	private static (AddressSuggester Suggester, FakeTimeProvider Clock, TaskCompletionSource<Result<SuggestAddressesResponse>> Pending, List<IReadOnlyList<AddressMatch>> Delivered) Arrange()
	{
		var sender = Substitute.For<ISender>();
		var pending = new TaskCompletionSource<Result<SuggestAddressesResponse>>();
		sender.Send(Arg.Any<SuggestAddressesQuery>(), Arg.Any<CancellationToken>()).Returns(pending.Task);
		var clock = new FakeTimeProvider();
		var delivered = new List<IReadOnlyList<AddressMatch>>();
		return (new AddressSuggester(sender, clock, delivered.Add), clock, pending, delivered);
	}
	#endregion
}
