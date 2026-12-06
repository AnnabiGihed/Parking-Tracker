namespace ParkingTracker.Application.Features.ClientConfig.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the place on the phone where the last good answer of <c>GET client-config</c> is kept (the preferences, not the
///              device database), so that an offline start still knows the minimum version and the data source mode.
/// </summary>
public interface IClientConfigCache
{
	#region Methods
	/// <summary>
	/// Reads the kept answer.
	/// </summary>
	/// <returns>A task with the kept text, or <see langword="null"/> when none is kept.</returns>
	Task<string?> ReadAsync();

	/// <summary>
	/// Keeps an answer, replacing the one kept before.
	/// </summary>
	/// <param name="json">The answer as JSON.</param>
	/// <returns>A task that completes when the answer is kept.</returns>
	Task WriteAsync(string json);
	#endregion
}
