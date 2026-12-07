using ParkingTracker.Domain.Features.VehicleCatalogue.Errors;
using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="VehicleMakeResolver"/>: the code, the name and the aliases resolve through the compact key,
///              an unlisted or empty spelling resolves to none, and an alias that leads to two codes is refused.
/// </summary>
public sealed class VehicleMakeResolverTests
{
	#region Static Instances
	/// <summary>
	/// A small make file.
	/// </summary>
	private static readonly VehicleMakeEntry[] Entries =
	[
		new("volkswagen", "Volkswagen", ["VW"]),
		new("mercedes-benz", "Mercedes-Benz", ["Mercedes", "Mercedes AMG"]),
		new("skoda", "Škoda", []),
	];
	#endregion

	#region Resolution Tests
	/// <summary>
	/// Verifies that the code, the name and the aliases resolve, whatever the case, punctuation and accents.
	/// </summary>
	/// <param name="spelling">The spelling.</param>
	/// <param name="expected">The expected make code.</param>
	[Theory]
	[InlineData("VW", "volkswagen")]
	[InlineData("vw", "volkswagen")]
	[InlineData("Volkswagen", "volkswagen")]
	[InlineData("MERCEDES", "mercedes-benz")]
	[InlineData("MERCEDES BENZ", "mercedes-benz")]
	[InlineData("mercedes-benz", "mercedes-benz")]
	[InlineData("Mercedes AMG", "mercedes-benz")]
	[InlineData("SKODA", "skoda")]
	[InlineData("Škoda", "skoda")]
	public void Resolve_ListedSpelling_ShouldGiveTheCode(string spelling, string expected)
	{
		var resolver = VehicleMakeResolver.Create(Entries).Value;

		resolver.Resolve(spelling).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that an unlisted, missing or empty spelling gives no code.
	/// </summary>
	/// <param name="spelling">The spelling.</param>
	[Theory]
	[InlineData("Lancia")]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" - ")]
	public void Resolve_UnlistedSpelling_ShouldGiveNone(string? spelling)
	{
		VehicleMakeResolver.Create(Entries).Value.Resolve(spelling).Should().BeNull();
	}
	#endregion

	#region Creation Tests
	/// <summary>
	/// Verifies that a spelling that leads to two codes is refused and names both.
	/// </summary>
	[Fact]
	public void Create_AliasOfTwoMakes_ShouldFail()
	{
		var result = VehicleMakeResolver.Create([.. Entries, new VehicleMakeEntry("vauxhall", "Vauxhall", ["VW"])]);

		result.Error.Should().Be(VehicleCatalogueErrors.MakeAliasAmbiguous("VW", "volkswagen", "vauxhall"));
	}

	/// <summary>
	/// Verifies that a code listed twice is refused.
	/// </summary>
	[Fact]
	public void Create_DuplicateCode_ShouldFail()
	{
		var result = VehicleMakeResolver.Create([new VehicleMakeEntry("opel", "Opel", []), new VehicleMakeEntry("opel", "Vauxhall", [])]);

		result.Error.Should().Be(VehicleCatalogueErrors.MakeCodeDuplicate("opel"));
	}

	/// <summary>
	/// Verifies that a missing alias list counts as empty.
	/// </summary>
	[Fact]
	public void Create_NullAliases_ShouldCountAsEmpty()
	{
		var result = VehicleMakeResolver.Create([new VehicleMakeEntry("opel", "Opel", null!)]);

		result.IsSuccess.Should().BeTrue();
		result.Value.Resolve("OPEL").Should().Be("opel");
	}

	/// <summary>
	/// Verifies that two makes whose spellings differ only in punctuation collide, because the compact key ignores punctuation.
	/// </summary>
	[Fact]
	public void Create_CompactKeyCollisionAcrossPunctuation_ShouldFail()
	{
		var result = VehicleMakeResolver.Create([new VehicleMakeEntry("first", "First", ["A-B"]), new VehicleMakeEntry("second", "Second", ["AB"])]);

		result.Error.Should().Be(VehicleCatalogueErrors.MakeAliasAmbiguous("AB", "first", "second"));
	}

	/// <summary>
	/// Verifies that the entries are copied: a change to the source list afterwards does not change the resolver.
	/// </summary>
	[Fact]
	public void Create_SourceListChangedAfterwards_ShouldNotChangeTheResolver()
	{
		var list = new List<VehicleMakeEntry> { new("opel", "Opel", []) };
		var resolver = VehicleMakeResolver.Create(list).Value;

		list.Add(new VehicleMakeEntry("fiat", "Fiat", []));

		resolver.Entries.Should().ContainSingle();
		resolver.Resolve("Fiat").Should().BeNull();
	}

	/// <summary>
	/// Verifies that the same spelling twice for one make is accepted.
	/// </summary>
	[Fact]
	public void Create_AliasRepeatedForOneMake_ShouldSucceed()
	{
		var result = VehicleMakeResolver.Create([new VehicleMakeEntry("opel", "Opel", ["Opel Vauxhall", "OPEL / VAUXHALL"])]);

		result.IsSuccess.Should().BeTrue();
		result.Value.Resolve("Opel-Vauxhall").Should().Be("opel");
	}
	#endregion
}
