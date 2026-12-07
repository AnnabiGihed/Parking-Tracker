using ParkingTracker.Domain.Features.VehicleCatalogue.Errors;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.VehicleCatalogue.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Resolves the spelling of a make in a source to the stable make code, through the curated make file. A spelling is
///              compared by its compact key, so "Mercedes-Benz" and "MERCEDES BENZ" meet. A spelling that no entry lists has no
///              code here; giving a code to a make above the registration threshold is the job of the catalogue builder.
/// </summary>
public sealed class VehicleMakeResolver
{
	#region Fields
	/// <summary>
	/// The make code of every compact key.
	/// </summary>
	private readonly Dictionary<string, string> codeByKey;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleMakeResolver"/> class.
	/// </summary>
	/// <param name="entries">The entries of the make file.</param>
	/// <param name="codeByKey">The make code of every compact key.</param>
	private VehicleMakeResolver(IReadOnlyList<VehicleMakeEntry> entries, Dictionary<string, string> codeByKey)
	{
		Entries = entries;
		this.codeByKey = codeByKey;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the entries the resolver was built from, in file order.
	/// </summary>
	public IReadOnlyList<VehicleMakeEntry> Entries { get; }
	#endregion

	#region Factory Methods
	/// <summary>
	/// Builds the resolver from the entries of the make file.
	/// </summary>
	/// <param name="entries">The entries; each code, display name and alias is a spelling of its make.</param>
	/// <returns>The resolver, or a failure for a code listed twice or naming the first spelling that leads to two different codes. A missing alias list counts as empty, and the entries are copied.</returns>
	public static Result<VehicleMakeResolver> Create(IReadOnlyList<VehicleMakeEntry> entries)
	{
		ArgumentNullException.ThrowIfNull(entries);

		var copy = entries.ToArray();
		var codes = new Dictionary<string, string>(StringComparer.Ordinal);
		var seenCodes = new HashSet<string>(StringComparer.Ordinal);
		foreach (var entry in copy)
		{
			if (!seenCodes.Add(entry.Code))
			{
				return Result.Failure<VehicleMakeResolver>(VehicleCatalogueErrors.MakeCodeDuplicate(entry.Code));
			}

			foreach (var spelling in (entry.Aliases ?? []).Append(entry.Code).Append(entry.Name))
			{
				var key = VehicleTextKey.Compact(spelling);
				if (key.Length == 0)
				{
					continue;
				}

				if (codes.TryGetValue(key, out var existing) && !string.Equals(existing, entry.Code, StringComparison.Ordinal))
				{
					return Result.Failure<VehicleMakeResolver>(VehicleCatalogueErrors.MakeAliasAmbiguous(key, existing, entry.Code));
				}

				codes[key] = entry.Code;
			}
		}

		return new VehicleMakeResolver(Array.AsReadOnly(copy), codes);
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Looks up the make code of a spelling.
	/// </summary>
	/// <param name="spelling">The make as a source writes it, or its text key.</param>
	/// <returns>The make code, or <see langword="null"/> when no entry lists the spelling.</returns>
	public string? Resolve(string? spelling)
	{
		var key = VehicleTextKey.Compact(spelling);
		return key.Length > 0 && codeByKey.TryGetValue(key, out var code) ? code : null;
	}
	#endregion
}
