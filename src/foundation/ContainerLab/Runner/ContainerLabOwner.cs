// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;

namespace GoldBull.ContainerLab.Runner;

/// <summary>Names the process that owns a helper container, and finds out whether such a process has ended.</summary>
/// <remarks>
/// <para>
/// A process is named by where it runs, its ID and its start time. Where it runs is the machine name, and on Linux also
/// the PID namespace and the WSL distribution, because containers and distributions can share a machine name. An owner of
/// somewhere else is never taken for gone: its process cannot be seen from here. The one exception is an owner of this WSL
/// distribution that is older than the distribution, which ran before its last restart.
/// </para>
/// </remarks>
internal static class ContainerLabOwner
{
	private const string WSL_MARK = "/wsl:";

	// Linux derives a start time from the boot time, which differs slightly between two readings.
	private static readonly TimeSpan _tolerance = TimeSpan.FromSeconds(5);

	private static readonly Lazy<DateTime?> _distributionStart = new(GetDistributionStart);

	/// <summary>Gets where this process runs.</summary>
	/// <value>The machine name with what tells apart the process spaces that share it.</value>
	public static string Machine { get; } = GetMachine();

	/// <summary>Gets the name of this process.</summary>
	/// <value>The place, the process ID and the start time, separated by semicolons.</value>
	public static string Current { get; } = GetCurrent();

	/// <summary>Finds out whether the process that a name stands for has ended.</summary>
	/// <param name="owner">A name as <see cref="Current"/> gives it.</param>
	/// <returns><see langword="true"/> only when the process is known to have ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="owner"/> is <see langword="null"/>.</exception>
	public static bool IsGone(string owner)
	{
		ArgumentNullException.ThrowIfNull(owner);

		if (owner.Split(';') is not [string machine, string id, string ticks]
			|| !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int processId)
			|| !long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out long started)
			|| started > DateTime.MaxValue.Ticks)
		{
			return false;
		}

		if (machine != Machine)
		{
			return _distributionStart.Value is { } start && IsSameDistribution(machine) && new DateTime(started, DateTimeKind.Utc) < start - _tolerance;
		}

		try
		{
			using Process process = Process.GetProcessById(processId);

			// Another start time means another process that got the same ID.
			return (process.StartTime.ToUniversalTime() - new DateTime(started, DateTimeKind.Utc)).Duration() > _tolerance;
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
		if (OperatingSystem.IsWindows())
		{
			return $"{Environment.MachineName}/windows";
		}

		string space = new FileInfo("/proc/self/ns/pid").LinkTarget ?? "unix";

		return Environment.GetEnvironmentVariable("WSL_DISTRO_NAME") is { Length: > 0 } distribution
			? $"{Environment.MachineName}{WSL_MARK}{distribution}/{space}"
			: $"{Environment.MachineName}/{space}";
	}

	private static bool IsSameDistribution(string machine) =>
		Machine.Contains(WSL_MARK, StringComparison.Ordinal) && machine.StartsWith(Machine[..(Machine.LastIndexOf('/') + 1)], StringComparison.Ordinal);

	// Process 1 tells when the distribution started only when it is the one of the distribution: in a sandbox or a
	// container it is something else, and much younger than processes that still run.
	private static DateTime? GetDistributionStart()
	{
		if (!Machine.Contains(WSL_MARK, StringComparison.Ordinal))
		{
			return null;
		}

		try
		{
			using Process first = Process.GetProcessById(1);

			return first.ProcessName.StartsWith("init", StringComparison.Ordinal) || first.ProcessName == "systemd"
				? first.StartTime.ToUniversalTime()
				: null;
		}
		catch (Exception exception) when (exception is ArgumentException or Win32Exception or InvalidOperationException)
		{
			return null;
		}
	}
}

