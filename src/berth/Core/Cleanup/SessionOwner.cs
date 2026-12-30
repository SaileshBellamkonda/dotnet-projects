using System.ComponentModel;

namespace GoldBull.Berth.Cleanup;

/// <summary>
/// Names the process that owns a session, and tells whether such a process has ended.
/// </summary>
/// <remarks>
/// The value is <c>machine;process id;start time</c>. The machine includes the system and, on Linux, the process
/// namespace: Windows, its WSL distributions and containers may share a name but not their processes. A restart gives a
/// WSL distribution another process namespace, so the machine names the distribution too.
/// </remarks>
internal static class SessionOwner
{
	private const string WSL_MARK = "/wsl:";

	// Linux derives a start time from the boot time, which differs slightly between two readings.
	private static readonly TimeSpan _tolerance = TimeSpan.FromSeconds(5);

	private static readonly Lazy<DateTime?> _distributionStart = new(GetDistributionStart);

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
	public static bool IsGone(string value) => IsGone(value, Machine, _distributionStart.Value);

	/// <summary>
	/// Tells whether the owner a value names has ended, as a process of the given machine sees it.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="self">The machine of this process.</param>
	/// <param name="distributionStart">When the WSL distribution of this process started; <see langword="null" /> outside one.</param>
	/// <returns><see langword="false" /> when it runs, belongs to another machine, or cannot be told.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="value" /> or <paramref name="self" /> is <see langword="null" />.</exception>
	internal static bool IsGone(string value, string self, DateTime? distributionStart)
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(self);

		if (value.Split(';') is not [string machine, string id, string ticks]
			|| !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int processId)
			|| !long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out long started)
			|| started > DateTime.MaxValue.Ticks)
		{
			return false;
		}

		if (machine != self)
		{
			// An owner of this distribution that is older than the distribution ran before its last restart.
			return distributionStart is { } start && IsSameDistribution(machine, self) && new DateTime(started, DateTimeKind.Utc) < start - _tolerance;
		}

		try
		{
			using Process process = Process.GetProcessById(processId);

			// Another start time means another process that got the same id.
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

	private static bool IsSameDistribution(string machine, string self)
		=> self.Contains(WSL_MARK, StringComparison.Ordinal) && machine.StartsWith(self[..(self.LastIndexOf('/') + 1)], StringComparison.Ordinal);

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
