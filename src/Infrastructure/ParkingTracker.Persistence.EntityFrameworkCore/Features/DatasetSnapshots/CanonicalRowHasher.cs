using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Computes the content hash of a snapshot while its rows are copied, so no dataset is held in memory. The hash is the
///              SHA-256 of one byte stream, the canonical row encoding, version 1:
///              <list type="number">
///              <item><description>A header: the text <c>pt-rows-v1</c>, then the name of the table, each as a text value.</description></item>
///              <item><description>For each row in the order written, each column value in the order of the table columns, without the snapshot and the position.</description></item>
///              <item><description>A trailer: the number of rows as a 32-bit integer.</description></item>
///              </list>
///              A value is one tag byte followed by its payload, all numbers little-endian. <c>0x00</c>: null, no payload. <c>T</c>:
///              text, a 32-bit length in bytes and the UTF-8 bytes. <c>I</c>: a 32-bit integer. <c>L</c>: a 64-bit integer.
///              <c>B</c>: a boolean, one byte. <c>N</c>: a decimal without trailing zeros, its four 32-bit parts from
///              <see cref="decimal.GetBits(decimal)"/>. <c>A</c>: an integer array, a 32-bit count and the 32-bit integers.
///              <c>G</c>: a geometry, a 32-bit length and its little-endian well-known binary without the spatial reference
///              identifier, so the exact floating-point coordinates are hashed. The same rows in the same order give the same hash
///              in every process; a changed, added, removed or reordered row gives another. A change of this encoding is a change
///              of the hash of every snapshot, so it needs a new version tag.
/// </summary>
internal sealed class CanonicalRowHasher : IDisposable
{
	#region Constants
	/// <summary>
	/// The version tag of the encoding.
	/// </summary>
	public const string EncodingVersion = "pt-rows-v1";
	#endregion

	#region Static Instances
	/// <summary>
	/// Writes geometries as little-endian well-known binary without a spatial reference identifier.
	/// </summary>
	private static readonly WKBWriter GeometryWriter = new(ByteOrder.LittleEndian, false);
	#endregion

	#region Fields
	/// <summary>
	/// The running hash.
	/// </summary>
	private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

	/// <summary>
	/// The buffer that numbers are written through.
	/// </summary>
	private readonly byte[] number = new byte[sizeof(long)];
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CanonicalRowHasher"/> class and writes the header.
	/// </summary>
	/// <param name="table">The name of the table the rows go to.</param>
	public CanonicalRowHasher(string table)
	{
		AppendValue(EncodingVersion);
		AppendValue(table);
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Appends the column values of one row.
	/// </summary>
	/// <param name="values">The values, in the order of the columns.</param>
	/// <exception cref="NotSupportedException">A value has a type the encoding does not define.</exception>
	public void AppendRow(IReadOnlyList<object?> values)
	{
		ArgumentNullException.ThrowIfNull(values);
		foreach (var value in values)
		{
			AppendValue(value);
		}
	}

	/// <summary>
	/// Appends the trailer and returns the hash.
	/// </summary>
	/// <param name="rowCount">The number of rows appended.</param>
	/// <returns>The content hash.</returns>
	public ContentHash Finish(int rowCount)
	{
		AppendInt32(rowCount);
		return ContentHash.Create(Convert.ToHexStringLower(hash.GetHashAndReset())).Value;
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		hash.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Appends one tagged value.
	/// </summary>
	/// <param name="value">The value.</param>
	private void AppendValue(object? value)
	{
		switch (value)
		{
			case null:
				hash.AppendData([0]);
				break;
			case string text:
				AppendTag('T');
				AppendBytes(Encoding.UTF8.GetBytes(text));
				break;
			case int integer:
				AppendTag('I');
				AppendInt32(integer);
				break;
			case long wide:
				AppendTag('L');
				BinaryPrimitives.WriteInt64LittleEndian(number, wide);
				hash.AppendData(number);
				break;
			case bool flag:
				AppendTag('B');
				hash.AppendData([flag ? (byte)1 : (byte)0]);
				break;
			case decimal amount:
				AppendDecimal(amount);
				break;
			case int[] integers:
				AppendIntegers(integers);
				break;
			case DateOnly day:
				AppendTag('D');
				AppendInt32(day.DayNumber);
				break;
			case Geometry geometry:
				AppendTag('G');
				AppendBytes(GeometryWriter.Write(geometry));
				break;
			default:
				throw new NotSupportedException($"The canonical row encoding has no form for {value.GetType().Name}.");
		}
	}

	/// <summary>
	/// Appends a decimal as the four parts of its value without trailing zeros.
	/// </summary>
	/// <param name="amount">The decimal.</param>
	private void AppendDecimal(decimal amount)
	{
		AppendTag('N');
		foreach (var part in decimal.GetBits(amount / 1.0000000000000000000000000000m))
		{
			AppendInt32(part);
		}
	}

	/// <summary>
	/// Appends an integer array as its count and its integers.
	/// </summary>
	/// <param name="integers">The array.</param>
	private void AppendIntegers(int[] integers)
	{
		AppendTag('A');
		AppendInt32(integers.Length);
		foreach (var item in integers)
		{
			AppendInt32(item);
		}
	}

	/// <summary>
	/// Appends a tag byte.
	/// </summary>
	/// <param name="tag">The tag.</param>
	private void AppendTag(char tag) => hash.AppendData([(byte)tag]);

	/// <summary>
	/// Appends a length-prefixed byte string.
	/// </summary>
	/// <param name="bytes">The bytes.</param>
	private void AppendBytes(byte[] bytes)
	{
		AppendInt32(bytes.Length);
		hash.AppendData(bytes);
	}

	/// <summary>
	/// Appends a 32-bit integer, little-endian.
	/// </summary>
	/// <param name="value">The integer.</param>
	private void AppendInt32(int value)
	{
		BinaryPrimitives.WriteInt32LittleEndian(number, value);
		hash.AppendData(number.AsSpan(0, sizeof(int)));
	}
	#endregion
}
