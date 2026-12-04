using ParkingTracker.RefreshJobs.Features.Upstream;

namespace ParkingTracker.RefreshJobs.Tests.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="LimitedStream"/>: a read that stays within the limit succeeds, the first byte past it throws
///              <see cref="LimitedStream.LimitExceededException"/>, and the synchronous read is limited like the asynchronous one.
/// </summary>
public sealed class LimitedStreamTests
{
	#region Read Tests
	/// <summary>
	/// Verifies that a body of exactly the limit is read in full.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_WithABodyOfExactlyTheLimit_ShouldReadItAll()
	{
		using var limited = new LimitedStream(new MemoryStream(new byte[10]), 10);
		using var copy = new MemoryStream();

		await limited.CopyToAsync(copy);

		copy.Length.Should().Be(10);
	}

	/// <summary>
	/// Verifies that a body one byte over the limit throws on the read that passes it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_WithABodyOverTheLimit_ShouldThrowLimitExceeded()
	{
		using var limited = new LimitedStream(new MemoryStream(new byte[11]), 10);
		using var copy = new MemoryStream();

		var read = async () => await limited.CopyToAsync(copy).ConfigureAwait(false);

		await read.Should().ThrowAsync<LimitedStream.LimitExceededException>();
	}

	/// <summary>
	/// Verifies that the synchronous read stops a body over the limit, and reads one of exactly the limit.
	/// </summary>
	[Fact]
	public void Read_Synchronously_ShouldApplyTheSameLimit()
	{
		var buffer = new byte[16];
		using var within = new LimitedStream(new MemoryStream(new byte[10]), 10);
		using var over = new LimitedStream(new MemoryStream(new byte[11]), 10);

		var allowed = within.Read(buffer, 0, buffer.Length);
		var refused = () => over.Read(buffer, 0, buffer.Length);

		allowed.Should().Be(10);
		refused.Should().Throw<LimitedStream.LimitExceededException>();
	}
	#endregion
}
