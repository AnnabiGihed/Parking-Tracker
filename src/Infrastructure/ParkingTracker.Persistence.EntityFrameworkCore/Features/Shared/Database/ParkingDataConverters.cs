using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The value converters that more than one entity configuration of the parking data needs, kept in one place so the
///              same value object is stored the same way everywhere. Each converter writes the single text or number the value
///              object wraps and rebuilds it through its factory, which stays the only way to make a valid value.
/// </summary>
internal static class ParkingDataConverters
{
	#region Static Instances
	/// <summary>
	/// Stores an <see cref="AreaCode"/> as its slug.
	/// </summary>
	public static readonly ValueConverter<AreaCode, string> AreaCodeText = new(code => code.Value, text => AreaCode.Create(text).Value);

	/// <summary>
	/// Stores a <see cref="ContentHash"/> as its 64 hexadecimal characters.
	/// </summary>
	public static readonly ValueConverter<ContentHash, string> ContentHashText = new(hash => hash.Value, text => ContentHash.Create(text).Value);

	/// <summary>
	/// Stores a <see cref="FailureCode"/> as its dotted code.
	/// </summary>
	public static readonly ValueConverter<FailureCode?, string> FailureCodeText = new(code => code!.Value, text => FailureCode.Create(text).Value);

	/// <summary>
	/// Stores a <see cref="DatasetSnapshotId"/> as its GUID.
	/// </summary>
	public static readonly ValueConverter<DatasetSnapshotId, Guid> SnapshotIdGuid = new(id => id.Value, value => new DatasetSnapshotId(value));

	/// <summary>
	/// Stores an optional <see cref="DatasetSnapshotId"/> as its GUID; a missing identifier stays null in the column.
	/// </summary>
	public static readonly ValueConverter<DatasetSnapshotId?, Guid> OptionalSnapshotIdGuid = new(id => id!.Value, value => new DatasetSnapshotId(value));
	#endregion
}
