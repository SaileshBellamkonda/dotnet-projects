#nullable enable

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace GoldBull.Berth.Cleanup;

/// <summary>
/// Names the process that owns a session, and tells whether such a process has ended.
/// </summary>
/// <remarks>
/// The value is <c>machine;process id;start time</c>. The machine includes the system and, on Linux, the process
/// namespace: Windows, its WSL distributions and containers may share a name but not their processes.
/// </remarks>
internal static class SessionOwner
{
	// Linux derives a start time from the boot time, which differs slightly between two readings.
	private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(5);

	/// <summary>
	/// Gets the machine as this process sees it.
	/// </summary>
	/// <value>The machine.</value>
	public static string Machine { get; } = GetMachine();

	/// <summary>
	/// Gets the value that names this process.
	/// </summary>
	/// <value>The value.</value>
	public static string Current { get; } = GetCurrent();

	/// <summary>
	/// Tells whether the owner a value names has ended.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><see langword="false" /> when it runs, belongs to another machine, or cannot be told.</returns>
	public static bool IsGone(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		if (value.Split(';') is not [var machine, var id, var ticks] || machine != Machine
			|| !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int processId)
			|| !long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out long started))
		{
			return false;
		}

		try
		{
			using Process process = Process.GetProcessById(processId);

			// Another start time means another process that got the same id.
			return (process.StartTime.ToUniversalTime() - new DateTime(started, DateTimeKind.Utc)).Duration() > Tolerance;
		}
		catch (ArgumentException)
		{
			return true;
		}
		catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
		{
			return false;
		}
	}

	private static string GetCurrent()
	{
		using Process process = Process.GetCurrentProcess();
		return string.Create(CultureInfo.InvariantCulture, $"{Machine};{process.Id};{process.StartTime.ToUniversalTime().Ticks}");
	}

	private static string GetMachine()
	{
		string space = OperatingSystem.IsWindows() ? "windows" : new FileInfo("/proc/self/ns/pid").LinkTarget ?? "unix";
		return $"{Environment.MachineName}/{space}";
	}
}
