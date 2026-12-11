using System.Text.Json;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the plain document of an account resource into the UTF-8 JSON that is encrypted and back, with one fixed set of
///              options (camelCase, nulls written, no indentation), so what is stored does not change with the settings of the host.
/// </summary>
public static class ResourceJson
{
	#region Static Instances
	/// <summary>
	/// The options of the stored documents.
	/// </summary>
	private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = false };
	#endregion

	#region Public Methods
	/// <summary>
	/// Writes a document as UTF-8 JSON.
	/// </summary>
	/// <typeparam name="T">The type of the document.</typeparam>
	/// <param name="document">The document.</param>
	/// <returns>The bytes of the JSON text.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
	public static byte[] Serialize<T>(T document)
	{
		ArgumentNullException.ThrowIfNull(document);
		return JsonSerializer.SerializeToUtf8Bytes(document, Options);
	}

	/// <summary>
	/// Reads a document from UTF-8 JSON.
	/// </summary>
	/// <typeparam name="T">The type of the document.</typeparam>
	/// <param name="utf8Json">The bytes of the JSON text.</param>
	/// <returns>The document, or <see langword="null"/> when the bytes are not such a document.</returns>
	public static T? TryDeserialize<T>(ReadOnlySpan<byte> utf8Json)
		where T : class
	{
		try
		{
			return JsonSerializer.Deserialize<T>(utf8Json, Options);
		}
		catch (JsonException)
		{
			return null;
		}
	}
	#endregion
}
