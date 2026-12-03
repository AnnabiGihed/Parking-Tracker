using System.Diagnostics;
using System.Globalization;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the peak memory of the jobs host for the log line of a run (architecture 5.6, memory budget of 288 MB): the
///              cgroup v2 file <c>memory.peak</c> of the container, which counts everything the container used since it started, and the
///              peak working set of the process as the fallback outside a container.
/// </summary>
public static class MemoryProbe
{
	#region Constants
	/// <summary>
	/// The file of the cgroup v2 peak, in bytes.
	/// </summary>
	private const string CgroupPeakFile = "/sys/fs/cgroup/memory.peak";
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the peak memory.
	/// </summary>
	/// <returns>The peak of the container in bytes, or the peak working set of the process when the cgroup file cannot be read.</returns>
	public static long PeakBytes()
	{
		return ReadCgroupPeak(CgroupPeakFile) ?? Process.GetCurrentProcess().PeakWorkingSet64;
	}

	/// <summary>
	/// Reads a cgroup peak file.
	/// </summary>
	/// <param name="path">The path of the file.</param>
	/// <returns>The number of bytes in the file, or <see langword="null"/> when it is missing or not a number.</returns>
	public static long? ReadCgroupPeak(string path)
	{
		try
		{
			return long.TryParse(File.ReadAllText(path).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) ? bytes : null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}
	#endregion
}
