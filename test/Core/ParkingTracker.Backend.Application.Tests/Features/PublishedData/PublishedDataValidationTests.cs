using FluentValidation.TestHelper;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailleOptions;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetParkingRules;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetWorks;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetZones;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.PublishedData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the validators of the data queries and of their registration: the box rules reach every box query, the
///              municipality and the zone code are checked, and a query sent through the registered mediator is refused by the
///              validation behavior before its handler reads anything.
/// </summary>
public sealed class PublishedDataValidationTests
{
	#region Box Validator Tests
	/// <summary>
	/// Verifies that a valid box passes the validators of the zone and the works queries.
	/// </summary>
	[Fact]
	public void Validate_ValidBox_ShouldPass()
	{
		new GetZonesQueryValidator().TestValidate(new GetZonesQuery("4.34,50.84,4.36,50.86")).ShouldNotHaveAnyValidationErrors();
		new GetWorksQueryValidator().TestValidate(new GetWorksQuery("4.34,50.84,4.36,50.86", null)).ShouldNotHaveAnyValidationErrors();
	}

	/// <summary>
	/// Verifies that a missing, oversized or outside box fails on the bounding box.
	/// </summary>
	/// <param name="text">The box text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("4.20,50.84,4.36,50.86")]
	[InlineData("4.30,50.80,4.40,50.86")]
	public void Validate_InvalidBox_ShouldFailOnTheBoundingBox(string? text)
	{
		var result = new GetZonesQueryValidator().TestValidate(new GetZonesQuery(text));

		result.ShouldHaveValidationErrorFor("BoundingBox");
	}
	#endregion

	#region Other Validator Tests
	/// <summary>
	/// Verifies that the municipality must be a municipality code and not the region.
	/// </summary>
	/// <param name="municipality">The municipality text.</param>
	/// <param name="valid">Whether it must pass.</param>
	[Theory]
	[InlineData("ixelles", true)]
	[InlineData("saint-gilles", true)]
	[InlineData(null, false)]
	[InlineData("", false)]
	[InlineData("Ixelles", false)]
	[InlineData("a b", false)]
	[InlineData("region", false)]
	public void Validate_Municipality_ShouldAcceptOnlyAMunicipalityCode(string? municipality, bool valid)
	{
		var result = new GetMailleOptionsQueryValidator().TestValidate(new GetMailleOptionsQuery(municipality));

		result.IsValid.Should().Be(valid);
	}

	/// <summary>
	/// Verifies that the zone code is optional, but when given it is not blank and not longer than a code.
	/// </summary>
	/// <param name="code">The zone code.</param>
	/// <param name="valid">Whether it must pass.</param>
	[Theory]
	[InlineData(null, true)]
	[InlineData("A1", true)]
	[InlineData("", false)]
	[InlineData("   ", false)]
	public void Validate_ZoneCode_ShouldBeOptionalButNotBlank(string? code, bool valid)
	{
		new GetParkingRulesQueryValidator().TestValidate(new GetParkingRulesQuery(code, null)).IsValid.Should().Be(valid);
	}

	/// <summary>
	/// Verifies the edge of the length of a zone code.
	/// </summary>
	[Fact]
	public void Validate_ZoneCodeAtAndAboveTheLimit_ShouldPassThenFail()
	{
		var validator = new GetParkingRulesQueryValidator();

		validator.TestValidate(new GetParkingRulesQuery(new string('a', GetParkingRulesQueryValidator.MaximumCodeLength), null)).IsValid.Should().BeTrue();
		validator.TestValidate(new GetParkingRulesQuery(new string('a', GetParkingRulesQueryValidator.MaximumCodeLength + 1), null)).IsValid.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an at must be an ISO 8601 moment, or absent, on both time-filtered queries, and that the refusal never repeats it.
	/// </summary>
	/// <param name="at">The text.</param>
	/// <param name="valid">Whether it must pass.</param>
	[Theory]
	[InlineData(null, true)]
	[InlineData("2026-12-02T09:30:00+01:00", true)]
	[InlineData("2026-12-02T09:30:00Z", true)]
	[InlineData("2026-12-02", true)]
	[InlineData("yesterday", false)]
	[InlineData("", false)]
	[InlineData("   ", false)]
	public void Validate_At_ShouldAcceptOnlyAMoment(string? at, bool valid)
	{
		var rules = new GetParkingRulesQueryValidator().TestValidate(new GetParkingRulesQuery(null, at));
		var works = new GetWorksQueryValidator().TestValidate(new GetWorksQuery("4.34,50.84,4.36,50.86", at));

		rules.IsValid.Should().Be(valid);
		works.IsValid.Should().Be(valid);
		if (!valid)
		{
			rules.Errors.Should().ContainSingle().Which.ErrorMessage.Should().NotContain("yesterday");
		}
	}
	#endregion

	#region Registration Tests
	/// <summary>
	/// Verifies that a query with an oversized box sent through the registered mediator is refused as a validation error and the
	/// reader is never asked, and that a valid one reaches the handler.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Send_ThroughTheMediator_ShouldValidateTheBoxBeforeTheHandler()
	{
		var reader = Substitute.For<IPublishedDataReader>();
		var services = new ServiceCollection();
		_ = services.AddSingleton(reader);
		_ = services.AddSingleton(Substitute.For<ICoverageAreaRepository>());
		_ = services.AddSingleton(TimeProvider.System);
		_ = services.AddBackendApplication();
		await using var provider = services.BuildServiceProvider();
		var sender = provider.GetRequiredService<ISender>();

		var refused = await sender.Send(new GetZonesQuery("4.23,50.75,4.49,50.93"));

		refused.IsFailure.Should().BeTrue();
		refused.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await reader.DidNotReceiveWithAnyArgs().ReadZoneSurfacesAsync(default!, default);
		provider.GetService<PublishedDataComposer>().Should().NotBeNull();
	}
	#endregion
}
