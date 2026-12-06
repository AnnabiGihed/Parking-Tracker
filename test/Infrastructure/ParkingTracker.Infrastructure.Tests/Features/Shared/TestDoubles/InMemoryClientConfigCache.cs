using ParkingTracker.Application.Features.ClientConfig.Abstractions;

namespace ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A kept client configuration in memory for tests, with the switches a test needs to make the storage fail.
/// </summary>
public sealed class InMemoryClientConfigCache : IClientConfigCache
{
	#region Properties
	/// <summary>
	/// Gets or sets the kept text, or <see langword="null"/> when none is kept.
	/// </summary>
	public string? Kept { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether reading throws an <see cref="IOException"/>.
	/// </summary>
	public bool FailReads { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether writing throws an <see cref="IOException"/>.
	/// </summary>
	public bool FailWrites { get; set; }

	/// <summary>
	/// Gets how many times the configuration was written.
	/// </summary>
	public int Writes { get; private set; }
	#endregion

	#region IClientConfigCache Implementation
	/// <inheritdoc />
	public Task<string?> ReadAsync() => FailReads ? throw new IOException("read failed") : Task.FromResult(Kept);

	/// <inheritdoc />
	public Task WriteAsync(string json)
	{
		if (FailWrites)
		{
			throw new IOException("write failed");
		}

		Kept = json;
		Writes++;
		return Task.CompletedTask;
	}
	#endregion
}
