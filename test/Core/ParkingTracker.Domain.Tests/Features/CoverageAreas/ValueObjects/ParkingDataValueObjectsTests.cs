using System.Text;
using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Domain.Tests.Features.CoverageAreas.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the shapes of the parking data value objects: <see cref="AreaCode"/>, <see cref="FailureCode"/>,
///              <see cref="ContentHash"/> and <see cref="RefreshSchedule"/>.
/// </summary>
public sealed class ParkingDataValueObjectsTests
{
	#region Area Code Tests
	/// <summary>
	/// Verifies that municipality slugs and the region code are accepted.
	/// </summary>
	/// <param name="text">The code.</param>
	[Theory]
	[InlineData("bruxelles")]
	[InlineData("sint-jans-molenbeek")]
	[InlineData("region")]
	[InlineData("a1")]
	public void AreaCode_Create_Slug_ShouldSucceed(string text)
	{
		AreaCode.Create(text).Value.Value.Should().Be(text);
	}

	/// <summary>
	/// Verifies that blank, upper-case, digit-first, double-hyphen, trailing-hyphen and over-long codes are refused.
	/// </summary>
	/// <param name="text">The code.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("Bruxelles")]
	[InlineData("1000")]
	[InlineData("sint--gillis")]
	[InlineData("ixelles-")]
	[InlineData("etterbeek_x")]
	[InlineData("abcdefghijabcdefghijabcdefghijabcdefghijk")]
	public void AreaCode_Create_NotASlug_ShouldFail(string? text)
	{
		AreaCode.Create(text).Error.Should().Be(CoverageAreaErrors.AreaCodeInvalid);
	}

	/// <summary>
	/// Verifies that only the region code says it is the region.
	/// </summary>
	[Fact]
	public void AreaCode_IsRegion_ShouldOnlyHoldForRegion()
	{
		AreaCode.Region.IsRegion.Should().BeTrue();
		AreaCode.Create("bruxelles").Value.IsRegion.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that each of the 19 national codes gives the slug of its municipality, the id of the reference data.
	/// </summary>
	/// <param name="nationalCode">The national code.</param>
	/// <param name="slug">The expected slug.</param>
	[Theory]
	[InlineData("21001", "anderlecht")]
	[InlineData("21002", "auderghem")]
	[InlineData("21003", "berchem")]
	[InlineData("21004", "bruxelles")]
	[InlineData("21005", "etterbeek")]
	[InlineData("21006", "evere")]
	[InlineData("21007", "forest")]
	[InlineData("21008", "ganshoren")]
	[InlineData("21009", "ixelles")]
	[InlineData("21010", "jette")]
	[InlineData("21011", "koekelberg")]
	[InlineData("21012", "molenbeek")]
	[InlineData("21013", "saint-gilles")]
	[InlineData("21014", "saint-josse")]
	[InlineData("21015", "schaerbeek")]
	[InlineData("21016", "uccle")]
	[InlineData("21017", "watermael")]
	[InlineData("21018", "woluwe-lambert")]
	[InlineData("21019", "woluwe-pierre")]
	public void AreaCode_FromNationalCode_Known_ShouldGiveTheSlug(string nationalCode, string slug)
	{
		AreaCode.FromNationalCode(nationalCode).Value.Value.Should().Be(slug);
	}

	/// <summary>
	/// Verifies that the national code and the UrbIS identifier of a municipality are derived from its slug.
	/// </summary>
	/// <param name="slug">The area code.</param>
	/// <param name="nationalCode">The expected national code.</param>
	/// <param name="urbisId">The expected UrbIS identifier.</param>
	[Theory]
	[InlineData("anderlecht", "21001", 7100)]
	[InlineData("bruxelles", "21004", 7400)]
	[InlineData("woluwe-pierre", "21019", 8900)]
	public void AreaCode_NationalCodeAndUrbisId_OfAMunicipality_ShouldBeDerivedFromTheSlug(string slug, string nationalCode, int urbisId)
	{
		var code = AreaCode.Create(slug).Value;

		code.NationalCode.Should().Be(nationalCode);
		code.UrbisId.Should().Be(urbisId);
	}

	/// <summary>
	/// Verifies that the region has neither a national code nor an UrbIS identifier.
	/// </summary>
	[Fact]
	public void AreaCode_NationalCodeAndUrbisId_OfTheRegion_ShouldBeNull()
	{
		AreaCode.Region.NationalCode.Should().BeNull();
		AreaCode.Region.UrbisId.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a code outside the 19 municipalities, or none, is refused.
	/// </summary>
	/// <param name="nationalCode">The national code.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("21000")]
	[InlineData("21020")]
	[InlineData("11001")]
	public void AreaCode_FromNationalCode_Unknown_ShouldFail(string? nationalCode)
	{
		AreaCode.FromNationalCode(nationalCode).Error.Should().Be(CoverageAreaErrors.NationalCodeUnknown);
	}

	/// <summary>
	/// Verifies that the default policy gives the municipality outlines the age of the map layers.
	/// </summary>
	[Fact]
	public void FreshnessPolicy_Default_ShouldCoverTheOutlinesWithTheMapLayerAge()
	{
		FreshnessPolicy.Default.MaximumAgeOf(SourceKind.AreaOutlines).Should().Be(FreshnessPolicy.MapLayerMaximumAge);
		Enum.GetValues<SourceKind>().Should().OnlyContain(source => FreshnessPolicy.Default.MaximumAges.ContainsKey(source));
	}

	/// <summary>
	/// Verifies that the car models, which a monthly job refreshes, stay fresh for 62 days: two months, so a single failed month is not yet stale.
	/// </summary>
	[Fact]
	public void FreshnessPolicy_Default_ShouldKeepTheVehicleModelsFreshFor62Days()
	{
		FreshnessPolicy.VehicleModelsMaximumAge.Should().Be(TimeSpan.FromDays(62));
		FreshnessPolicy.Default.MaximumAgeOf(SourceKind.VehicleModels).Should().Be(FreshnessPolicy.VehicleModelsMaximumAge);
	}
	#endregion

	#region Failure Code Tests
	/// <summary>
	/// Verifies that the dotted codes the clients use are accepted.
	/// </summary>
	/// <param name="text">The code.</param>
	[Theory]
	[InlineData("ParkingBrussels.Timeout")]
	[InlineData("Refresh.GuardRejected")]
	[InlineData("UrbIS.Http503.Retry")]
	public void FailureCode_Create_Dotted_ShouldSucceed(string text)
	{
		FailureCode.Create(text).Value.Value.Should().Be(text);
	}

	/// <summary>
	/// Verifies that undotted, lower-case, empty-segment and spaced codes are refused.
	/// </summary>
	/// <param name="text">The code.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("Timeout")]
	[InlineData("refresh.Guard")]
	[InlineData("Refresh..Guard")]
	[InlineData("Refresh.Guard Rejected")]
	public void FailureCode_Create_NotDotted_ShouldFail(string? text)
	{
		FailureCode.Create(text).Error.Should().Be(CoverageAreaErrors.FailureCodeInvalid);
	}
	#endregion

	#region Content Hash Tests
	/// <summary>
	/// Verifies that the hash of the bytes is their SHA-256 in lowercase hexadecimal, and that the stored text reads back equal.
	/// </summary>
	[Fact]
	public void ContentHash_Compute_ShouldBeLowercaseSha256()
	{
		var hash = ContentHash.Compute(Encoding.UTF8.GetBytes("abc"));

		hash.Value.Should().Be("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
		ContentHash.Create(hash.Value).Value.Should().Be(hash);
	}

	/// <summary>
	/// Verifies that a hash that is not 64 lowercase hexadecimal characters is refused.
	/// </summary>
	/// <param name="text">The hash.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("abc")]
	[InlineData("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD")]
	public void ContentHash_Create_BadShape_ShouldFail(string? text)
	{
		ContentHash.Create(text).Error.Should().Be(CoverageAreaErrors.ContentHashInvalid);
	}
	#endregion

	#region Refresh Schedule Tests
	/// <summary>
	/// Verifies that five- and six-field expressions are accepted, with their fields joined by single spaces.
	/// </summary>
	/// <param name="text">The expression.</param>
	/// <param name="expected">The normalised expression.</param>
	[Theory]
	[InlineData("30 2 * * *", "30 2 * * *")]
	[InlineData("  0   */6 * * MON-FRI ", "0 */6 * * MON-FRI")]
	[InlineData("0 30 2 * * ?", "0 30 2 * * ?")]
	public void RefreshSchedule_Create_Cron_ShouldNormalise(string text, string expected)
	{
		var schedule = RefreshSchedule.Create(text, enabled: true).Value;

		schedule.CronExpression.Should().Be(expected);
		schedule.Enabled.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that blank expressions, a wrong number of fields and foreign characters are refused.
	/// </summary>
	/// <param name="text">The expression.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("* * * *")]
	[InlineData("* * * * * * *")]
	[InlineData("30 2 * * ; rm")]
	public void RefreshSchedule_Create_NotCron_ShouldFail(string? text)
	{
		RefreshSchedule.Create(text, enabled: true).Error.Should().Be(CoverageAreaErrors.ScheduleCronInvalid);
	}
	#endregion
}
