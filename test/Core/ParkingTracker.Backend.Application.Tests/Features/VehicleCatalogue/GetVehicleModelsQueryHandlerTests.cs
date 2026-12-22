using NSubstitute;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.VehicleCatalogue.Errors;
using ParkingTracker.Backend.Application.Features.VehicleCatalogue.Queries.GetVehicleModels;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="GetVehicleModelsQueryHandler"/> with the reader replaced (ADR-0048): a make code that is not well
///              formed is a validation error that never reaches the reader, a well-formed one is read for the region, models never
///              published are an empty answer with no freshness entry and a stable entity tag, and the entity tag changes with the
///              published snapshot and with the make.
/// </summary>
public sealed class GetVehicleModelsQueryHandlerTests
{
	#region Fields
	/// <summary>
	/// The reader of published rows.
	/// </summary>
	private readonly IPublishedDataReader reader = Substitute.For<IPublishedDataReader>();
	#endregion

	#region Validation Tests
	/// <summary>
	/// Verifies that a malformed make code is a validation error with the code of the problem type, and that nothing is read.
	/// </summary>
	/// <param name="makeCode">The make code.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("Tesla")]
	[InlineData("tesla-")]
	[InlineData("mercedes--benz")]
	[InlineData("tesla model")]
	public async Task Handle_WithAMalformedCode_ShouldFailWithAValidationErrorAndReadNothing(string? makeCode)
	{
		var result = await new GetVehicleModelsQueryHandler(reader).Handle(new GetVehicleModelsQuery(makeCode), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(VehicleCatalogueErrors.MakeCodeInvalid);
		result.Error.Code.Should().Be("VehicleMakeCode.Invalid");
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await reader.DidNotReceiveWithAnyArgs().ReadVehicleModelsAsync(default!, default!, default);
	}
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that the models of a make are answered in the order of the reader, with one fresh entry that carries the moment they were verified.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithPublishedModels_ShouldAnswerThemWithOneFreshEntry()
	{
		var verified = new DateTime(2026, 12, 22, 6, 20, 0, DateTimeKind.Utc);
		GivenPublished("tesla", DatasetSnapshotId.New(), verified);

		var result = await new GetVehicleModelsQueryHandler(reader).Handle(new GetVehicleModelsQuery("tesla"), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Select(model => model.Name).Should().Equal("MODEL Y", "MODEL 3");
		var entry = result.Value.Freshness.Should().ContainSingle().Which;
		(entry.Source, entry.Status, entry.VerifiedAtUtc, entry.Area).Should().Be((SourceKind.VehicleModels, FreshnessStatus.Fresh, verified, AreaCode.Region));
		result.Value.EntityTag.Should().MatchRegex("^\"[0-9a-f]{32}\"$");
		await reader.Received(1).ReadVehicleModelsAsync(Arg.Is<DataQuery>(query => query.Area == AreaCode.Region), "tesla", Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a well-formed code that has no model, or models never published, is an empty answer with no freshness entry and a stable tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithNothingPublished_ShouldAnswerEmptyWithAStableTag()
	{
		reader.ReadVehicleModelsAsync(Arg.Any<DataQuery>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<VehicleModelEntry>([], []));
		var handler = new GetVehicleModelsQueryHandler(reader);

		var first = await handler.Handle(new GetVehicleModelsQuery("tesla"), CancellationToken.None);
		var second = await handler.Handle(new GetVehicleModelsQuery("tesla"), CancellationToken.None);
		var other = await handler.Handle(new GetVehicleModelsQuery("dacia"), CancellationToken.None);

		first.IsSuccess.Should().BeTrue();
		first.Value.Rows.Should().BeEmpty();
		first.Value.Freshness.Should().BeEmpty();
		second.Value.EntityTag.Should().Be(first.Value.EntityTag);
		other.Value.EntityTag.Should().NotBe(first.Value.EntityTag);
	}

	/// <summary>
	/// Verifies that the same snapshot and make give the same tag, and that another snapshot or another make gives another.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheSnapshotOrTheMakeChanges_ShouldChangeTheEntityTag()
	{
		var snapshot = DatasetSnapshotId.New();
		var handler = new GetVehicleModelsQueryHandler(reader);
		GivenPublished("tesla", snapshot, DateTime.UtcNow);
		var before = (await handler.Handle(new GetVehicleModelsQuery("tesla"), CancellationToken.None)).Value.EntityTag;
		GivenPublished("tesla", snapshot, DateTime.UtcNow.AddDays(30));
		var verifiedAgain = (await handler.Handle(new GetVehicleModelsQuery("tesla"), CancellationToken.None)).Value.EntityTag;
		GivenPublished("dacia", snapshot, DateTime.UtcNow);
		var anotherMake = (await handler.Handle(new GetVehicleModelsQuery("dacia"), CancellationToken.None)).Value.EntityTag;
		GivenPublished("tesla", DatasetSnapshotId.New(), DateTime.UtcNow);

		var newerSnapshot = (await handler.Handle(new GetVehicleModelsQuery("tesla"), CancellationToken.None)).Value.EntityTag;

		verifiedAgain.Should().Be(before, "an equal snapshot verified again does not change what the phone holds");
		anotherMake.Should().NotBe(before);
		newerSnapshot.Should().NotBe(before);
	}
	#endregion

	#region Argument Tests
	/// <summary>
	/// Verifies that the constructor rejects a missing reader and the handler a missing query.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Constructor_NullArguments_ShouldThrowArgumentNullException()
	{
		var noReader = () => new GetVehicleModelsQueryHandler(null!); // null on purpose: proves the guard clause rejects it
		var noQuery = async () => await new GetVehicleModelsQueryHandler(reader).Handle(null!, CancellationToken.None).ConfigureAwait(false); // null on purpose: proves the guard clause rejects it

		noReader.Should().Throw<ArgumentNullException>();
		_ = await noQuery.Should().ThrowAsync<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the reader answer two models of a make from a published snapshot.
	/// </summary>
	/// <param name="makeCode">The make code the reader is asked for.</param>
	/// <param name="snapshot">The published snapshot.</param>
	/// <param name="verified">When the dataset was verified.</param>
	private void GivenPublished(string makeCode, DatasetSnapshotId snapshot, DateTime verified)
	{
		reader.ReadVehicleModelsAsync(Arg.Any<DataQuery>(), makeCode, Arg.Any<CancellationToken>()).Returns(new PublishedRows<VehicleModelEntry>(
			[new VehicleModelEntry(makeCode, "MODEL Y", 2020, 2026, 500), new VehicleModelEntry(makeCode, "MODEL 3", 2017, 2026, 400)],
			[new PublishedSource(AreaCode.Region, snapshot, verified)]));
	}
	#endregion
}
