using ParkingTracker.Application.Features.DataSources.Abstractions;

namespace ParkingTracker.Application.Features.DataSources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IDataSourceChoice"/> over an <see cref="AsyncLocal{T}"/>: the attempt belongs to the flow that began it and
///              to the tasks that flow starts afterwards, so parallel decisions and the ports they call in parallel each see their own.
///              One instance serves the whole app.
/// </summary>
public sealed class DataSourceChoice : IDataSourceChoice
{
	#region Fields
	/// <summary>
	/// The attempt of the current flow.
	/// </summary>
	private readonly AsyncLocal<DataSourceAttempt?> current = new();
	#endregion

	#region IDataSourceChoice Implementation
	/// <inheritdoc />
	public DataSourceAttempt? Current => current.Value;

	/// <inheritdoc />
	public DataSourceAttempt Begin(DataSourcePath path)
	{
		var previous = current.Value;
		var attempt = new DataSourceAttempt(path, _ => current.Value = previous);
		current.Value = attempt;
		return attempt;
	}
	#endregion
}
