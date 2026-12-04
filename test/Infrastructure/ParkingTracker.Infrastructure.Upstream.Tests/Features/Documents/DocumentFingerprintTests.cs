using System.Security.Cryptography;
using ParkingTracker.Infrastructure.Upstream.Features.Documents;

namespace ParkingTracker.Infrastructure.Upstream.Tests.Features.Documents;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="DocumentFingerprint"/>: the hash, the size and the PDF signature of a stream.
/// </summary>
public sealed class DocumentFingerprintTests
{
	#region Fingerprint Tests
	/// <summary>
	/// Verifies that a PDF gives its SHA-256 in lower-case hexadecimal and its size.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_Pdf_ShouldGiveHashAndLength()
	{
		var bytes = "%PDF-1.7 body"u8.ToArray();

		var content = await DocumentFingerprint.ReadAsync(new MemoryStream(bytes), CancellationToken.None);

		content.IsPdf.Should().BeTrue();
		content.Length.Should().Be(bytes.Length);
		content.Sha256.Should().Be(Convert.ToHexStringLower(SHA256.HashData(bytes)));
	}

	/// <summary>
	/// Verifies that a body that does not start with the signature, or holds only the signature, is not a PDF.
	/// </summary>
	/// <param name="text">The body.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("<html>not found</html>")]
	[InlineData("%PDF")]
	[InlineData("")]
	public async Task ReadAsync_NotAPdf_ShouldReportIt(string text)
	{
		var content = await DocumentFingerprint.ReadAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)), CancellationToken.None);

		content.IsPdf.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a signature split over several reads is still found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_SignatureSplitOverReads_ShouldBeAPdf()
	{
		var content = await DocumentFingerprint.ReadAsync(new OneByteStream("%PDF-1.4"u8.ToArray()), CancellationToken.None);

		content.IsPdf.Should().BeTrue();
		content.Length.Should().Be(8);
	}

	/// <summary>
	/// Verifies that a null stream is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_NullStream_ShouldThrow()
	{
		var read = () => DocumentFingerprint.ReadAsync(null!, CancellationToken.None);

		await read.Should().ThrowAsync<ArgumentNullException>();
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A stream that gives one byte per read, to split the signature over reads.
	/// </summary>
	private sealed class OneByteStream : MemoryStream
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="OneByteStream"/> class.
		/// </summary>
		/// <param name="bytes">The bytes of the stream.</param>
		public OneByteStream(byte[] bytes)
			: base(bytes)
		{
		}
		#endregion

		#region Stream Overrides
		/// <inheritdoc />
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			return base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
		}
		#endregion
	}
	#endregion
}
