using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveVehicle;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Tests.Features.Accounts;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.Errors;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="SaveVehicleCommandHandler"/> for the make of the vehicle (ADR-0042, ADR-0043): the domain holds no
///              list of makes, so the handler checks the code against the published vehicle makes and refuses an unknown one as a
///              validation failure before it reads the account; "other" is accepted without reading the published makes at all.
///              A save that passes the check goes on to the store, which these tests prove by the account lookup that follows.
/// </summary>
public sealed class SaveVehicleCommandHandlerTests
{
	#region Fields
	/// <summary>
	/// The reader of the published vehicle makes.
	/// </summary>
	private readonly IPublishedDataReader reader = Substitute.For<IPublishedDataReader>();

	/// <summary>
	/// The accounts, which know none: a save that reaches the store fails on the account.
	/// </summary>
	private readonly IUserAccountRepository accounts = Substitute.For<IUserAccountRepository>();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveVehicleCommandHandlerTests"/> class with two published makes.
	/// </summary>
	public SaveVehicleCommandHandlerTests()
	{
		_ = reader.ReadVehicleMakesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<VehicleMakeEntry>([new VehicleMakeEntry("renault", "Renault", []), new VehicleMakeEntry("tesla", "Tesla", [])], []));
	}
	#endregion

	#region Make Tests
	/// <summary>
	/// Verifies that a make that is not published is a validation failure with the code of the vehicle make error, and that the
	/// account is not read.
	/// </summary>
	/// <param name="make">The make code.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("trabant")]
	[InlineData("Renault")]
	[InlineData(" renault")]
	public async Task Handle_MakeNotPublished_ShouldFailAsAValidationError(string make)
	{
		var result = await Handler().Handle(Command(make), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(VehicleErrors.MakeUnknown);
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await accounts.DidNotReceiveWithAnyArgs().FindByIdAsync(default!, default);
	}

	/// <summary>
	/// Verifies that a published make passes the check and the save goes on to the account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_MakePublished_ShouldGoOnToTheAccount()
	{
		var result = await Handler().Handle(Command("renault"), CancellationToken.None);

		result.Error.Should().NotBe(VehicleErrors.MakeUnknown);
		await accounts.ReceivedWithAnyArgs(1).FindByIdAsync(default!, default);
	}

	/// <summary>
	/// Verifies that "other" is accepted, and that it is accepted without reading the published makes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_OtherMake_ShouldGoOnToTheAccountWithoutReadingTheMakes()
	{
		var result = await Handler().Handle(Command("other"), CancellationToken.None);

		result.Error.Should().NotBe(VehicleErrors.MakeUnknown);
		await accounts.ReceivedWithAnyArgs(1).FindByIdAsync(default!, default);
		await reader.DidNotReceiveWithAnyArgs().ReadVehicleMakesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that nothing published means no make but "other" is known: the save is refused and not stored unchecked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_NoMakesPublished_ShouldRefuseEveryMakeButOther()
	{
		_ = reader.ReadVehicleMakesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<VehicleMakeEntry>([], []));

		var result = await Handler().Handle(Command("renault"), CancellationToken.None);

		result.Error.Should().Be(VehicleErrors.MakeUnknown);
	}

	/// <summary>
	/// Verifies that the constructor rejects a missing argument.
	/// </summary>
	[Fact]
	public void Constructor_NullArguments_ShouldThrowArgumentNullException()
	{
		var noVehicles = () => new SaveVehicleCommandHandler(null!, reader); // null on purpose: proves the guard clause rejects it
		var noReader = () => new SaveVehicleCommandHandler(Store(), null!); // null on purpose: proves the guard clause rejects it

		noVehicles.Should().Throw<ArgumentNullException>();
		noReader.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the handler over the substitutes.
	/// </summary>
	/// <returns>The handler.</returns>
	private SaveVehicleCommandHandler Handler() => new(Store(), reader);

	/// <summary>
	/// Builds the store of the vehicles over the substitutes.
	/// </summary>
	/// <returns>The store.</returns>
	private ResourceStore<AccountVehicle> Store()
	{
		return new ResourceStore<AccountVehicle>(
			accounts,
			Substitute.For<IAccountResourceRepository<AccountVehicle>>(),
			Substitute.For<IAccountResourceCipher>(),
			Substitute.For<IUnitOfWork>(),
			new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero)),
			NullLogger<ResourceStore<AccountVehicle>>.Instance);
	}

	/// <summary>
	/// Builds a command that creates the vehicle of the test data with the given make.
	/// </summary>
	/// <param name="make">The make code.</param>
	/// <returns>The command.</returns>
	private static SaveVehicleCommand Command(string make)
	{
		return new SaveVehicleCommand(Guid.NewGuid(), ProfileTestData.Vehicle() with { Make = make }, ResourceWriteCondition.CreateOnly);
	}
	#endregion
}
