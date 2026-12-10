using NSubstitute;
using ParkingTracker.Application.Features.AddressSearch.Abstractions;
using ParkingTracker.Application.Features.AddressSearch.Queries.SuggestAddresses;
using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.AddressSearch.Queries.SuggestAddresses;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the address suggestion query: the typed text is trimmed before it leaves the phone, the suggestions are
///              returned in order, a failed service is a failed result, and text under three characters or too long, or a limit outside
///              1 to 10, is rejected.
/// </summary>
public sealed class SuggestAddressesQueryHandlerTests
{
	#region Handler Tests
	/// <summary>
	/// Verifies that the trimmed text is suggested for with the limit and every suggestion is returned in order.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_Text_ShouldSuggestForTrimmedTextAndReturnEveryMatch()
	{
		var suggestions = Substitute.For<IAddressSuggestions>();
		var first = new AddressMatch(new GeoPoint(50.85, 4.35), "Rue Neuve");
		suggestions.SuggestAsync("Rue Neuve", 3, Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<AddressMatch>>([first]));

		var result = await new SuggestAddressesQueryHandler(suggestions).Handle(new SuggestAddressesQuery("  Rue Neuve ", 3), CancellationToken.None);

		result.Value.Matches.Should().Equal(first);
	}

	/// <summary>
	/// Verifies that a failed service is returned as the failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ServiceFails_ShouldReturnTheFailure()
	{
		var down = new Error("Photon.Timeout", "address suggestions timed out");
		var suggestions = Substitute.For<IAddressSuggestions>();
		suggestions.SuggestAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<AddressMatch>>(down));

		var result = await new SuggestAddressesQueryHandler(suggestions).Handle(new SuggestAddressesQuery("abc"), CancellationToken.None);

		result.Error.Should().Be(down);
	}
	#endregion

	#region Validation Tests
	/// <summary>
	/// Verifies that only a text of at least three characters after trimming is accepted.
	/// </summary>
	/// <param name="text">The typed text.</param>
	/// <param name="expected">Whether the query is valid.</param>
	[Theory]
	[InlineData("Rue", true)]
	[InlineData("  Rue  ", true)]
	[InlineData("ab", false)]
	[InlineData("  ab  ", false)]
	[InlineData("", false)]
	public void Validate_Text_ShouldNeedThreeTrimmedCharacters(string text, bool expected)
	{
		new SuggestAddressesQueryValidator().Validate(new SuggestAddressesQuery(text)).IsValid.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a text longer than the limit is rejected.
	/// </summary>
	[Fact]
	public void Validate_TooLong_ShouldBeRejected()
	{
		var text = new string('a', SuggestAddressesQueryValidator.MaxLength + 1);

		new SuggestAddressesQueryValidator().Validate(new SuggestAddressesQuery(text)).IsValid.Should().BeFalse();
	}

	/// <summary>
	/// Verifies which limits are accepted: 1 to 10.
	/// </summary>
	/// <param name="limit">The number of suggestions asked for.</param>
	/// <param name="expected">Whether the query is valid.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(10, true)]
	[InlineData(11, false)]
	public void Validate_Limit_ShouldAcceptOneToTen(int limit, bool expected)
	{
		new SuggestAddressesQueryValidator().Validate(new SuggestAddressesQuery("Rue Neuve", limit)).IsValid.Should().Be(expected);
	}
	#endregion
}
