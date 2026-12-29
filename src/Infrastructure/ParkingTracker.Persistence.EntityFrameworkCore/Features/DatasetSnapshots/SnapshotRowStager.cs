using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Npgsql;
using NpgsqlTypes;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.HouseNumbers;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the rows of a snapshot into their table with Npgsql binary <c>COPY</c> (ADR-0010), on the connection of the
///              server context so the copy joins the transaction the caller opened on it (<c>Database.BeginTransactionAsync</c>); a
///              rollback then removes the rows. This is the one way of writing to the row tables that bypasses the change tracker, a
///              recorded deviation: the rows are immutable facts. Rows are pulled from the stream one at a time, so a dataset is never
///              held in memory, and the content hash is computed as they pass (<see cref="CanonicalRowHasher"/>). A row's position in the
///              stream becomes its <c>Ordinal</c>. A failure, including a cancelled stream, abandons the copy; inside a transaction
///              the caller then rolls it back.
/// </summary>
internal sealed class SnapshotRowStager : ISnapshotRowStager
{
	#region Static Instances
	/// <summary>
	/// The columns of the two sector tables after the snapshot and the position, in the order of the values of
	/// <see cref="ReferenceRowJson.ToValues(SectorDefinition)"/>.
	/// </summary>
	private static readonly Column[] SectorColumns =
	[
		Text("SectorId"), Text("Name"), Text("NameNl"), Text("Municipality"), Amount("South"), Amount("West"), Amount("North"), Amount("East"),
		Json("Sources"), Json("Streets"), Json("Tolerances"),
	];
	#endregion

	#region Fields
	/// <summary>
	/// The server database context, whose connection and transaction the copy uses.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SnapshotRowStager"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public SnapshotRowStager(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region ISnapshotRowStager Implementation
	/// <inheritdoc />
	public Task<StagedRows> StageZoneSurfacesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<ZoneSurface> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"zone_surfaces",
			[Text("ZoneId"), Text("FrenchName"), Text("DutchName"), Text("Municipality"), Whole("ColourCode"), Text("ZoneCode"), Shape("Shape")],
			snapshotId,
			rows,
			row => [row.Id, row.FrenchName, row.DutchName, row.Municipality, row.ColourCode, row.ZoneCode, SnapshotGeometry.ToMultiPolygon(row.Shape)],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageReservedSpacesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<ReservedSpace> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"reserved_spaces",
			[Shape("Position"), Whole("ReservationType")],
			snapshotId,
			rows,
			row => [SnapshotGeometry.ToPoint(row.Point), row.ReservationType],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageSectorMaillesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<SectorMaille> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"sector_mailles",
			[Shape("Shape"), Text("ZoneCode"), Text("NameFrench")],
			snapshotId,
			rows,
			row => [SnapshotGeometry.ToMultiPolygon(row.Shape), row.ZoneCode, row.NameFrench],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageAddressPointsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<AddressPoint> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"address_points",
			[Shape("Position"), Text("Text"), Whole("HouseNumber"), Text("HouseLetter")],
			snapshotId,
			rows,
			row => [SnapshotGeometry.ToPoint(row.Position), row.Text, row.House.Number, row.House.Letter],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageParkingRulesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<ParkingRuleEntry> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"parking_rules",
			[
				Text("Code"), Text("ZoneType"), Text("Name"), new("PaidDays", (NpgsqlDbType)((int)NpgsqlDbType.Array | (int)NpgsqlDbType.Integer)), Text("StartHour"), Text("EndHour"),
				new("PaidOnHolidays", NpgsqlDbType.Boolean), Amount("Charge60"), Whole("FreeTime"), Whole("MaxTime"), Amount("Fee"), Text("ActiveFrom"), Text("DisabledOn"),
			],
			snapshotId,
			rows,
			row => [
				row.Code,
				row.Rule.Type?.ToString(),
				row.Rule.Name,
				row.Rule.PaidDays.Select(day => (int)day).Order().ToArray(),
				row.Rule.StartHour,
				row.Rule.EndHour,
				row.Rule.PaidOnHolidays,
				row.Rule.Charge60,
				row.Rule.FreeTime,
				row.Rule.MaxTime,
				row.Rule.Fee,
				row.ActiveFrom,
				row.DisabledOn,
			],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageWorksAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<WorkEntry> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"works",
			[Shape("Shape"), Text("Kind"), Text("Title"), Text("Place"), Text("ToText"), Text("FromText"), Text("PerformedBy"), Text("Link"), Text("StartsAt"), Text("EndsAt")],
			snapshotId,
			rows,
			row => [SnapshotGeometry.ToGeometry(row.Item), row.Item.Kind.ToString(), row.Item.Title, row.Item.Where, row.Item.To, row.Item.From, row.Item.By, row.Item.Link, row.StartsAt, row.EndsAt],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageCarParksAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<CarPark> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"car_parks",
			[Shape("Position"), Text("Name"), Text("Address"), Text("Capacity"), Text("DisabledCapacity"), Text("Operator"), Text("Phone"), Text("MaxHeight")],
			snapshotId,
			rows,
			row => [SnapshotGeometry.ToPoint(row.Point), row.Name, row.Address, row.Capacity, row.DisabledCapacity, row.Operator, row.Phone, row.MaxHeight],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageChargingPointsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<ChargingPoint> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"charging_points",
			[Shape("Position"), Text("Operator"), Text("Points"), Text("Power"), Text("Standard"), Text("Type")],
			snapshotId,
			rows,
			row => [SnapshotGeometry.ToPoint(row.Point), row.Operator, row.Points, row.Power, row.Standard, row.Type],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageOfficialDocumentsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<SourceFingerprint> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"official_documents",
			[Text("Url"), Text("ETag"), new("Length", NpgsqlDbType.Bigint), Text("LastModified"), Text("Sha256")],
			snapshotId,
			rows,
			row => [row.Url, row.ETag, row.Length, row.LastModified, row.Sha256],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageAreaOutlinesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<AreaOutline> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"area_outlines",
			[Text("AreaCode"), Text("NationalCode"), Text("FrenchName"), Text("DutchName"), Shape("Shape")],
			snapshotId,
			rows,
			row => [row.Area.Value, row.NationalCode, row.FrenchName, row.DutchName, SnapshotGeometry.ToMultiPolygon(row.Shape)],
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageMunicipalitiesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<Municipality> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"reference_municipalities",
			[Text("MunicipalityId"), Text("Name"), Text("NameNl"), Text("Mu"), Text("Kind"), Json("Prefixes"), Json("Lims"), Text("NoteKey")],
			snapshotId,
			rows,
			ReferenceRowJson.ToValues,
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageCitySectorsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<SectorDefinition> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync("reference_city_sectors", SectorColumns, snapshotId, rows, ReferenceRowJson.ToValues, cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageToleranceSectorsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<SectorDefinition> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync("reference_tolerance_sectors", SectorColumns, snapshotId, rows, ReferenceRowJson.ToValues, cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageVehicleMakesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<VehicleMakeEntry> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"reference_vehicle_makes",
			[Text("MakeCode"), Text("Name"), Json("Aliases")],
			snapshotId,
			rows,
			ReferenceRowJson.ToValues,
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageLowEmissionZoneRulesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<LowEmissionRuleEntry> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"reference_lez_rules",
			[Text("FuelGroup"), Text("Step"), Flag("Allowed"), Day("LastAllowedDay"), Day("RulesReadOn")],
			snapshotId,
			rows,
			ReferenceRowJson.ToValues,
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<StagedRows> StageVehicleModelsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<VehicleModelEntry> rows, CancellationToken cancellationToken = default)
	{
		return CopyAsync(
			"reference_vehicle_models",
			[Text("MakeCode"), Text("Name"), Whole("FirstYear"), Whole("LastYear"), Whole("Registrations")],
			snapshotId,
			rows,
			ReferenceRowJson.ToValues,
			cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Describes a text column.
	/// </summary>
	/// <param name="name">The column name.</param>
	/// <returns>The column.</returns>
	private static Column Text(string name) => new(name, NpgsqlDbType.Text);

	/// <summary>
	/// Describes an integer column.
	/// </summary>
	/// <param name="name">The column name.</param>
	/// <returns>The column.</returns>
	private static Column Whole(string name) => new(name, NpgsqlDbType.Integer);

	/// <summary>
	/// Describes a boolean column.
	/// </summary>
	/// <param name="name">The column name.</param>
	/// <returns>The column.</returns>
	private static Column Flag(string name) => new(name, NpgsqlDbType.Boolean);

	/// <summary>
	/// Describes a date column.
	/// </summary>
	/// <param name="name">The column name.</param>
	/// <returns>The column.</returns>
	private static Column Day(string name) => new(name, NpgsqlDbType.Date);

	/// <summary>
	/// Describes a decimal column.
	/// </summary>
	/// <param name="name">The column name.</param>
	/// <returns>The column.</returns>
	private static Column Amount(string name) => new(name, NpgsqlDbType.Numeric);

	/// <summary>
	/// Describes a <c>jsonb</c> column, written as the text of the document.
	/// </summary>
	/// <param name="name">The column name.</param>
	/// <returns>The column.</returns>
	private static Column Json(string name) => new(name, NpgsqlDbType.Jsonb);

	/// <summary>
	/// Describes a geometry column.
	/// </summary>
	/// <param name="name">The column name.</param>
	/// <returns>The column.</returns>
	private static Column Shape(string name) => new(name, NpgsqlDbType.Geometry);

	/// <summary>
	/// Copies a stream of rows into a table, hashing them on the way.
	/// </summary>
	/// <typeparam name="TSource">The type of the source rows.</typeparam>
	/// <param name="table">The table.</param>
	/// <param name="columns">The columns after the snapshot and the position, in the order of the values of a row.</param>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The source rows.</param>
	/// <param name="toValues">Turns a source row into its column values, in the order of <paramref name="columns"/>.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	private async Task<StagedRows> CopyAsync<TSource>(
		string table,
		Column[] columns,
		DatasetSnapshotId snapshotId,
		IAsyncEnumerable<TSource> rows,
		Func<TSource, object?[]> toValues,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(snapshotId);
		ArgumentNullException.ThrowIfNull(rows);
		var openedHere = await OpenIfClosedAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			return await ImportAsync(table, columns, snapshotId, rows, toValues, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			if (openedHere)
			{
				await dbContext.Database.CloseConnectionAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>
	/// Opens the connection of the context when it is closed; an open connection, and the transaction on it, is left as it is.
	/// </summary>
	/// <param name="cancellationToken">Cancels the open.</param>
	/// <returns><see langword="true"/> when this call opened the connection and so must close it.</returns>
	private async Task<bool> OpenIfClosedAsync(CancellationToken cancellationToken)
	{
		var connection = (NpgsqlConnection)dbContext.Database.GetDbConnection();
		if (connection.State == System.Data.ConnectionState.Open)
		{
			return false;
		}

		await dbContext.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		return true;
	}

	/// <summary>
	/// Runs the binary import of one table on the open connection of the context.
	/// </summary>
	/// <typeparam name="TSource">The type of the source rows.</typeparam>
	/// <param name="table">The table.</param>
	/// <param name="columns">The columns after the snapshot and the position.</param>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The source rows.</param>
	/// <param name="toValues">Turns a source row into its column values.</param>
	/// <param name="cancellationToken">Cancels the import.</param>
	/// <returns>The number of rows written and their hash.</returns>
	private async Task<StagedRows> ImportAsync<TSource>(
		string table,
		Column[] columns,
		DatasetSnapshotId snapshotId,
		IAsyncEnumerable<TSource> rows,
		Func<TSource, object?[]> toValues,
		CancellationToken cancellationToken)
	{
		var connection = (NpgsqlConnection)dbContext.Database.GetDbConnection();
		var names = string.Join(", ", columns.Select(column => $"\"{column.Name}\""));
		var statement = $"COPY {table} (\"SnapshotId\", \"Ordinal\", {names}) FROM STDIN (FORMAT BINARY)"; // not-user-text: SQL statement, never shown
		var importer = await connection.BeginBinaryImportAsync(statement, cancellationToken).ConfigureAwait(false);
		await using (importer.ConfigureAwait(false))
		{
			var staged = await WriteRowsAsync(importer, table, columns, snapshotId, rows, toValues, cancellationToken).ConfigureAwait(false);
			_ = await importer.CompleteAsync(cancellationToken).ConfigureAwait(false);
			return staged;
		}
	}

	/// <summary>
	/// Streams the rows into an open import and hashes them as they pass.
	/// </summary>
	/// <typeparam name="TSource">The type of the source rows.</typeparam>
	/// <param name="importer">The open import.</param>
	/// <param name="table">The table, which starts the hash.</param>
	/// <param name="columns">The columns after the snapshot and the position.</param>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The source rows.</param>
	/// <param name="toValues">Turns a source row into its column values.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The number of rows written and their hash.</returns>
	private static async Task<StagedRows> WriteRowsAsync<TSource>(
		NpgsqlBinaryImporter importer,
		string table,
		Column[] columns,
		DatasetSnapshotId snapshotId,
		IAsyncEnumerable<TSource> rows,
		Func<TSource, object?[]> toValues,
		CancellationToken cancellationToken)
	{
		using var hasher = new CanonicalRowHasher(table);
		var count = 0;
		await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
		{
			var values = toValues(row);
			await WriteRowAsync(importer, snapshotId, count, columns, values, cancellationToken).ConfigureAwait(false);
			hasher.AppendRow(values);
			count++;
		}

		return new StagedRows(count, hasher.Finish(count));
	}

	/// <summary>
	/// Writes one row: the snapshot, the position and the column values.
	/// </summary>
	/// <param name="importer">The open import.</param>
	/// <param name="snapshotId">The snapshot the row belongs to.</param>
	/// <param name="ordinal">The position of the row in the snapshot.</param>
	/// <param name="columns">The columns after the snapshot and the position.</param>
	/// <param name="values">The column values.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the row is written.</returns>
	private static async Task WriteRowAsync(NpgsqlBinaryImporter importer, DatasetSnapshotId snapshotId, int ordinal, Column[] columns, object?[] values, CancellationToken cancellationToken)
	{
		await importer.StartRowAsync(cancellationToken).ConfigureAwait(false);
		await importer.WriteAsync(snapshotId.Value, NpgsqlDbType.Uuid, cancellationToken).ConfigureAwait(false);
		await importer.WriteAsync(ordinal, NpgsqlDbType.Integer, cancellationToken).ConfigureAwait(false);
		for (var index = 0; index < columns.Length; index++)
		{
			await WriteValueAsync(importer, values[index], columns[index].Type, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Writes one value of a row with the type its column has.
	/// </summary>
	/// <param name="importer">The open copy.</param>
	/// <param name="value">The value, <see langword="null"/> for a null.</param>
	/// <param name="type">The type of the column.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the value is written.</returns>
	/// <exception cref="NotSupportedException">The value has a type the copy does not write.</exception>
	private static Task WriteValueAsync(NpgsqlBinaryImporter importer, object? value, NpgsqlDbType type, CancellationToken cancellationToken)
	{
		return value switch
		{
			null => importer.WriteNullAsync(cancellationToken),
			string text => importer.WriteAsync(text, type, cancellationToken),
			int integer => importer.WriteAsync(integer, type, cancellationToken),
			long wide => importer.WriteAsync(wide, type, cancellationToken),
			bool flag => importer.WriteAsync(flag, type, cancellationToken),
			decimal amount => importer.WriteAsync(amount, type, cancellationToken),
			int[] integers => importer.WriteAsync(integers, type, cancellationToken),
			DateOnly day => importer.WriteAsync(day, type, cancellationToken),
			Geometry geometry => importer.WriteAsync(geometry, type, cancellationToken),
			_ => throw new NotSupportedException($"The copy has no form for {value.GetType().Name}."),
		};
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A column of a row table that the copy fills.
	/// </summary>
	/// <param name="Name">The column name.</param>
	/// <param name="Type">The PostgreSQL type of the column.</param>
	private readonly record struct Column(string Name, NpgsqlDbType Type);
	#endregion
}
