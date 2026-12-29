using NSubstitute;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The real decider over substitutes of the side of a shared car and of its server, for the tests of its callers.
/// </summary>
internal sealed class SharedCarSetup
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SharedCarSetup"/> class for one side of a shared car.
	/// </summary>
	/// <param name="role">The side, or <see langword="null"/> when it was never read although sharing is possible.</param>
	/// <param name="settings">The settings substitute of the test.</param>
	/// <param name="sender">The mediator substitute of the test.</param>
	/// <param name="clock">The clock of the test.</param>
	public SharedCarSetup(CarShareRole? role, ISettingsStore settings, ISender sender, TimeProvider clock)
	{
		Store.IsSharingPossible.Returns(role != CarShareRole.None);
		Store.Current.Returns(role is { } known ? new CarShareStatus(known, null, null, "key") : null);
		Store.RefreshAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		Client.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarAnswer>(new Error("Test.NoAnswer", "No answer.")));
		Decider = new CarDecider(sender, Store, Client, Config, settings, clock);
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the substitute for the side of the shared car.
	/// </summary>
	public ICarShareStore Store { get; } = Substitute.For<ICarShareStore>();

	/// <summary>
	/// Gets the substitute for the server, which has no answer unless a test gives one.
	/// </summary>
	public ICarShareClient Client { get; } = Substitute.For<ICarShareClient>();

	/// <summary>
	/// Gets the substitute for the client configuration.
	/// </summary>
	public IClientConfigProvider Config { get; } = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// Gets the decider under the callers.
	/// </summary>
	public CarDecider Decider { get; }
	#endregion
}
