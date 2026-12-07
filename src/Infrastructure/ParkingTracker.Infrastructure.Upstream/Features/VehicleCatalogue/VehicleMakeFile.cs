using System.Reflection;
using System.Text.Json;
using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Loads the curated make file <c>vehicle-makes.json</c>, an embedded resource of this project (ADR-0034) that changes
///              only by pull request, into a <see cref="VehicleMakeResolver"/>. The file lists every code of the device make list,
///              so a code is never renamed or removed (ADR-0031).
/// </summary>
public static class VehicleMakeFile
{
	#region Constants
	/// <summary>
	/// The name of the embedded resource.
	/// </summary>
	public const string ResourceName = "ParkingTracker.Infrastructure.Upstream.Data.vehicle-makes.json";
	#endregion

	#region Static Instances
	/// <summary>
	/// The failure of a file that is not valid JSON or lacks a code or a name.
	/// </summary>
	private static readonly Error Invalid = new("VehicleMakeFile.Invalid", "The vehicle make file is damaged.");
	#endregion

	#region Public Methods
	/// <summary>
	/// Loads the make file embedded in this assembly.
	/// </summary>
	/// <returns>The resolver, or a failure when the file is damaged or lists an alias for two makes.</returns>
	/// <exception cref="InvalidOperationException">The resource is missing, which is a build error and not a runtime condition.</exception>
	public static Result<VehicleMakeResolver> LoadEmbedded()
	{
		using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
			?? throw new InvalidOperationException($"The embedded resource {ResourceName} is missing.");
		using var reader = new StreamReader(stream);
		return Parse(reader.ReadToEnd());
	}

	/// <summary>
	/// Reads the text of a make file.
	/// </summary>
	/// <param name="json">The file content: an object with a <c>makes</c> array of <c>code</c>, <c>name</c> and <c>aliases</c>.</param>
	/// <returns>The resolver, or a <c>VehicleMakeFile.Invalid</c> failure for a damaged file, or the alias failure of the resolver.</returns>
	public static Result<VehicleMakeResolver> Parse(string json)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			var makes = JsonValues.Property(document.RootElement, "makes");
			if (makes.ValueKind != JsonValueKind.Array)
			{
				return Result.Failure<VehicleMakeResolver>(Invalid);
			}

			var entries = new List<VehicleMakeEntry>();
			foreach (var make in makes.EnumerateArray())
			{
				var code = JsonValues.Text(make, "code");
				var name = JsonValues.Text(make, "name");
				if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
				{
					return Result.Failure<VehicleMakeResolver>(Invalid);
				}

				var aliases = JsonValues.Property(make, "aliases");
				entries.Add(new VehicleMakeEntry(code, name, aliases.ValueKind == JsonValueKind.Array
					? [.. aliases.EnumerateArray().Where(alias => alias.ValueKind == JsonValueKind.String).Select(alias => alias.GetString()!)]
					: []));
			}

			return VehicleMakeResolver.Create(entries);
		}
		catch (JsonException)
		{
			return Result.Failure<VehicleMakeResolver>(Invalid);
		}
	}
	#endregion
}
