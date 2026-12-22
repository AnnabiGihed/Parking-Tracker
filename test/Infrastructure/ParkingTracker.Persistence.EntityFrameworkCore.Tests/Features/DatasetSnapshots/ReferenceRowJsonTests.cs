using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Tolerances;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.CitySectors;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Municipalities;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ToleranceSectors;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleMakes;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleModels;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="ReferenceRowJson"/>: the nested lists of the reference data rows survive the column text and back,
///              the text of the same records is always the same (the content hash depends on it), and the meaning of an empty side
///              cell follows the list a street sits in.
/// </summary>
public sealed class ReferenceRowJsonTests
{
	#region Static Instances
	/// <summary>
	/// A sector with every optional part present: an area, a fingerprint without an entity tag, a street with a postcode, and a
	/// tolerance agreement with a street of its own.
	/// </summary>
	private static readonly SectorDefinition Sector = new(
		"louise",
		"Louise",
		"Louiza",
		"bruxelles",
		new SectorArea(50.808, 4.345, 50.845, 4.392),
		[new SourceFingerprint("https://example.test/a.pdf", null, 1234, "Mon, 09 Feb 2026 10:31:20 GMT", "ab12")],
		[new SectorStreet("Avenue Louise", "Louizalaan", string.Empty, "2-10", "1050", true), new SectorStreet("Rue de la Régence", "Regentschapsstraat", "1-9", "2-8", null, true)],
		[new ToleranceAgreement("LIM_X", "Louise - Ixelles", "ixelles", [new SectorStreet("Rue Ernest Solvay", "Ernest Solvaystraat", "1-5", string.Empty, null, false)])]);
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that a sector with every optional part comes back equal from its row values.
	/// </summary>
	[Fact]
	public void ToSector_FromTheValuesOfASector_ShouldGiveTheSectorBack()
	{
		var values = ReferenceRowJson.ToValues(Sector);
		var row = new CitySectorRow
		{
			SectorId = (string)values[0]!,
			Name = (string)values[1]!,
			NameNl = (string)values[2]!,
			Municipality = (string?)values[3],
			South = (decimal?)values[4],
			West = (decimal?)values[5],
			North = (decimal?)values[6],
			East = (decimal?)values[7],
			Sources = (string)values[8]!,
			Streets = (string)values[9]!,
			Tolerances = (string)values[10]!,
		};

		var read = ReferenceRowJson.ToSector(row);

		read.Should().BeEquivalentTo(Sector, options => options.WithStrictOrdering());
		read.Streets.Should().OnlyContain(street => street.EmptyMeansWholeSide);
		read.Tolerances.Single().Streets.Should().OnlyContain(street => !street.EmptyMeansWholeSide);
	}

	/// <summary>
	/// Verifies that a sector without an area gives no bounds and reads back without one.
	/// </summary>
	[Fact]
	public void ToSector_FromASectorWithoutAnArea_ShouldReadBackWithoutOne()
	{
		var withoutArea = Sector with { Area = null, Municipality = null };
		var values = ReferenceRowJson.ToValues(withoutArea);

		values[3].Should().BeNull();
		values.Skip(4).Take(4).Should().OnlyContain(bound => bound == null);
		var row = new ToleranceSectorRow { SectorId = "louise", Name = "Louise", NameNl = "Louiza", Sources = "[]", Streets = "[]", Tolerances = "[]" };
		ReferenceRowJson.ToSector(row).Area.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a municipality comes back equal from its row values, with its lists and its note key.
	/// </summary>
	[Fact]
	public void ToMunicipality_FromTheValuesOfAMunicipality_ShouldGiveTheMunicipalityBack()
	{
		var municipality = new Municipality("auderghem", "Auderghem", "Oudergem", "AUDERGHEM", MunicipalityKind.Mailles, ["AUDR", "OUDR"], ["LIM_AUD_WABO"], "note-key");
		var values = ReferenceRowJson.ToValues(municipality);
		var row = new MunicipalityRow
		{
			MunicipalityId = (string)values[0]!,
			Name = (string)values[1]!,
			NameNl = (string)values[2]!,
			Mu = (string)values[3]!,
			Kind = (string)values[4]!,
			Prefixes = (string)values[5]!,
			Lims = (string)values[6]!,
			NoteKey = (string?)values[7],
		};

		ReferenceRowJson.ToMunicipality(row).Should().BeEquivalentTo(municipality, options => options.WithStrictOrdering());
	}

	/// <summary>
	/// Verifies that a vehicle make comes back equal from its row values, with its aliases and its accented name.
	/// </summary>
	[Fact]
	public void ToVehicleMake_FromTheValuesOfAMake_ShouldGiveTheMakeBack()
	{
		var make = new VehicleMakeEntry("citroen", "Citroën", ["Citroen", "Citroën C"]);
		var values = ReferenceRowJson.ToValues(make);
		var row = new VehicleMakeRow { MakeCode = (string)values[0]!, Name = (string)values[1]!, Aliases = (string)values[2]! };

		ReferenceRowJson.ToVehicleMake(row).Should().BeEquivalentTo(make, options => options.WithStrictOrdering());
		row.Aliases.Should().Be("[\"Citroen\",\"Citroën C\"]");
	}

	/// <summary>
	/// Verifies that a vehicle model comes back equal from its row values, with a year left empty.
	/// </summary>
	[Fact]
	public void ToVehicleModel_FromTheValuesOfAModel_ShouldGiveTheModelBack()
	{
		var model = new VehicleModelEntry("volkswagen", "ID.3", null, 2026, 300);
		var values = ReferenceRowJson.ToValues(model);
		var row = new VehicleModelRow { MakeCode = (string)values[0]!, Name = (string)values[1]!, FirstYear = (int?)values[2], LastYear = (int?)values[3], Registrations = (int)values[4]! };

		ReferenceRowJson.ToVehicleModel(row).Should().Be(model);
	}

	/// <summary>
	/// Verifies that the text of the same records is byte for byte the same, and that accented letters stay as they are.
	/// </summary>
	[Fact]
	public void WriteStreets_ForTheSameStreets_ShouldGiveTheSameTextWithoutEscapingLetters()
	{
		var first = ReferenceRowJson.WriteStreets(Sector.Streets);
		var second = ReferenceRowJson.WriteStreets([.. Sector.Streets]);

		second.Should().Be(first);
		first.Should().Contain("Régence").And.StartWith("[[\"Avenue Louise\",\"Louizalaan\",\"\",\"2-10\",\"1050\"]");
	}
	#endregion
}
