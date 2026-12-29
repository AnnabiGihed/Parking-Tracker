using ParkingTracker.Backend.Application.Features.CarSharing.Commands.JoinCarShare;
using ParkingTracker.Contracts.Features.CarSharing;

namespace ParkingTracker.Backend.Application.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests that no message that carries a share code prints it (ADR-0058), so that no log can hold one.
/// </summary>
public sealed class CarShareCodePrintingTests
{
	#region Constants
	/// <summary>
	/// A code.
	/// </summary>
	private const string Code = "ABCD-EFGH";
	#endregion

	#region Printing Tests
	/// <summary>
	/// Verifies that the request, the command and the answer print their name only.
	/// </summary>
	[Fact]
	public void ToString_OfAMessageWithACode_ShouldNotHoldTheCode()
	{
		object[] messages = [new JoinCarShareRequest(Code), new JoinCarShareCommand(Guid.NewGuid(), Code), new CarShareCodeResponse(Code, DateTimeOffset.UnixEpoch)];

		var printed = messages.Select(message => $"{message}").ToList();

		printed.Should().Equal(nameof(JoinCarShareRequest), nameof(JoinCarShareCommand), nameof(CarShareCodeResponse));
	}
	#endregion
}
