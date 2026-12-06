using ParkingTracker.Application.Features.DataSources.Abstractions;

namespace ParkingTracker.Application.Features.DataSources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IDataSourceLog"/> as a bounded list in memory; it is lost when the app ends, by design.
/// </summary>
public sealed class DataSourceLog : IDataSourceLog
{
	#region Constants
	/// <summary>
	/// How many entries are kept.
	/// </summary>
	public const int Capacity = 50;
	#endregion

	#region Fields
	/// <summary>
	/// Guards <see cref="entries"/>.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The entries, oldest first.
	/// </summary>
	private readonly List<string> entries = [];
	#endregion

	#region IDataSourceLog Implementation
	/// <inheritdoc />
	public IReadOnlyList<string> Entries
	{
		get
		{
			lock (gate)
			{
				return [.. entries];
			}
		}
	}

	/// <inheritdoc />
	public void Add(string entry)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(entry);
		lock (gate)
		{
			entries.Add(entry);
			if (entries.Count > Capacity)
			{
				entries.RemoveAt(0);
			}
		}
	}
	#endregion
}
