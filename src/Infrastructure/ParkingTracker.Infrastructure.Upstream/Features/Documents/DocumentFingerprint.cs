using System.Security.Cryptography;

namespace ParkingTracker.Infrastructure.Upstream.Features.Documents;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Fingerprints a document while its stream is read once, without keeping the bytes: the SHA-256, the size and whether
///              the bytes start like a PDF. The phone and the jobs host share it, so both judge a City document the same way.
/// </summary>
public static class DocumentFingerprint
{
	#region Constants
	/// <summary>
	/// The number of bytes that tell a PDF.
	/// </summary>
	private const int PdfSignatureLength = 4;

	/// <summary>
	/// The size of the read buffer, in bytes.
	/// </summary>
	private const int ReadBufferLength = 81920;
	#endregion

	#region Static Instances
	/// <summary>
	/// The first bytes of every PDF.
	/// </summary>
	private static readonly byte[] PdfSignature = "%PDF"u8.ToArray();
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the document stream once, to hash it, to count its bytes and to check its first bytes.
	/// </summary>
	/// <param name="body">The content stream, read once from start to end.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The fingerprint of the content.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
	public static async Task<DocumentContent> ReadAsync(Stream body, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(body);
		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		var signature = new byte[PdfSignatureLength];
		var buffer = new byte[ReadBufferLength];
		long length = 0;
		int read;
		while ((read = await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
		{
			if (length < PdfSignatureLength)
			{
				buffer.AsSpan(0, Math.Min(read, PdfSignatureLength - (int)length)).CopyTo(signature.AsSpan((int)length));
			}

			hash.AppendData(buffer, 0, read);
			length += read;
		}

		var isPdf = length > PdfSignatureLength && signature.AsSpan().SequenceEqual(PdfSignature);
		return new DocumentContent(isPdf, Convert.ToHexStringLower(hash.GetHashAndReset()), length);
	}
	#endregion
}
