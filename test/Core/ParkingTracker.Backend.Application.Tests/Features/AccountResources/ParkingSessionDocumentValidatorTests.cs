using Microsoft.Extensions.Time.Testing;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveParkingSession;
using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Backend.Application.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the car park rules of <see cref="ParkingSessionDocumentValidator"/> (ADR-0055): only the known codes, and never
///              together with a confirmed space.
/// </summary>
public sealed class ParkingSessionDocumentValidatorTests
{
	#region Validate Tests
	/// <summary>
	/// Verifies which combinations of the code and a confirmed space are accepted.
	/// </summary>
	/// <param name="placeKind">The code, or <see langword="null"/>.</param>
	/// <param name="spaceConfirmed">Whether the space is confirmed.</param>
	/// <param name="expected">Whether the session is accepted.</param>
	[Theory]
	[InlineData(null, true, true)]
	[InlineData(null, false, true)]
	[InlineData("CarParkGuessed", false, true)]
	[InlineData("CarParkConfirmed", false, true)]
	[InlineData("CarParkConfirmed", true, false)]
	[InlineData("Street", false, false)]
	[InlineData("carparkguessed", false, false)]
	[InlineData("", false, false)]
	public void Validate_PlaceKind_ShouldAcceptOnlyKnownCodesWithoutASpace(string? placeKind, bool spaceConfirmed, bool expected)
	{
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero));
		var session = new ParkingSessionDocument(clock.GetUtcNow(), 50.85, 4.35, 8, null, null, null, spaceConfirmed, placeKind);

		new ParkingSessionDocumentValidator(clock).Validate(session).IsValid.Should().Be(expected);
	}
	#endregion
}
