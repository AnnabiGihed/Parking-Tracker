namespace ParkingTracker.RefreshJobs.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads a stream up to a size limit and throws <see cref="LimitExceededException"/> on the first byte past it, so that a
///              body of unknown size is cut off while it is read and never kept.
/// </summary>
public sealed class LimitedStream : Stream
{
	#region Fields
	/// <summary>
	/// The stream that is read.
	/// </summary>
	private readonly Stream inner;

	/// <summary>
	/// The most bytes that may be read.
	/// </summary>
	private readonly long limit;

	/// <summary>
	/// The number of bytes read so far.
	/// </summary>
	private long total;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="LimitedStream"/> class.
	/// </summary>
	/// <param name="inner">The stream that is read.</param>
	/// <param name="limit">The most bytes that may be read.</param>
	public LimitedStream(Stream inner, long limit)
	{
		ArgumentNullException.ThrowIfNull(inner);
		this.inner = inner;
		this.limit = limit;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public override bool CanRead => true;

	/// <inheritdoc />
	public override bool CanSeek => false;

	/// <inheritdoc />
	public override bool CanWrite => false;

	/// <inheritdoc />
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc />
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}
	#endregion

	#region Stream Overrides
	/// <inheritdoc />
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
		total += read;
		return total > limit ? throw new LimitExceededException() : read;
	}

	/// <inheritdoc />
	public override int Read(byte[] buffer, int offset, int count)
	{
		var read = inner.Read(buffer, offset, count);
		total += read;
		return total > limit ? throw new LimitExceededException() : read;
	}

	/// <inheritdoc />
	public override void Flush()
	{
	}

	/// <inheritdoc />
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc />
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc />
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Says that the stream held more bytes than the limit.
	/// </summary>
	public sealed class LimitExceededException : Exception
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="LimitExceededException"/> class.
		/// </summary>
		public LimitExceededException()
			: base("The stream is larger than the limit.") // not-user-text: diagnostic of the jobs host, logged and never shown
		{
		}
		#endregion
	}
	#endregion
}
