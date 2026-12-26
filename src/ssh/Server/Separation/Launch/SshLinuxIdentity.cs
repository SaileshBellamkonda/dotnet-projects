// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Makes this process one of the service account, and proves that nothing of root is left.</summary>
/// <remarks>
/// <para>
/// setgroups(2), setresgid(2) and setresuid(2) are called as the functions of the C library, which change every thread
/// of the process (nptl(7)); the system calls of these names change the calling thread alone. The process is then made
/// not dumpable (prctl(2), PR_SET_DUMPABLE). That no new privileges can be gained (PR_SET_NO_NEW_PRIVS) is set by the
/// thread that starts the process, since a process that sets it for itself sets it for one thread only.
/// </para>
/// <para>
/// The proof reads <c>/proc/self/task/*/status</c> (proc(5)) and asks for root again. The capability bounding set is not
/// looked at: it stays, and without new privileges no program can use it (capabilities(7)).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static partial class SshLinuxIdentity
{
	// linux/prctl.h.
	private const int PR_SET_DUMPABLE = 4;

	// "Leave this id as it is" of setresuid(2).
	private const uint UNCHANGED = uint.MaxValue;

	private const string THREADS = "/proc/self/task";

	/// <summary>Takes the identity of an account for good.</summary>
	/// <param name="account">An unprivileged account.</param>
	/// <returns><see langword="true"/> when the identity was taken and proven; otherwise the process has to end.</returns>
	/// <remarks>The signal for the death of the parent is cleared by this, so it is asked for afterwards.</remarks>
	public static bool TryTake(SshLinuxAccount account)
	{
		ArgumentNullException.ThrowIfNull(account);

		if (account.IsPrivileged
			|| SetGroups(0, []) != 0
			|| SetGroupIds(account.Group, account.Group, account.Group) != 0
			|| SetUserIds(account.User, account.User, account.User) != 0
			|| SshSeparationNative.ProcessControl(PR_SET_DUMPABLE, 0, 0, 0, 0) != 0)
		{
			return false;
		}

		try
		{
			// Last: should one of these succeed, the process ends anyway.
			return EveryThreadHas(account)
				&& SetUserIds(UNCHANGED, 0, UNCHANGED) != 0
				&& SetGroupIds(UNCHANGED, 0, UNCHANGED) != 0
				&& SetGroups(1, [0]) != 0;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	/// <summary>Says what a thread's status has that a network process must not have.</summary>
	/// <param name="status">The text of the status file of a thread.</param>
	/// <param name="account">The account the thread has to belong to.</param>
	/// <returns>The name of the first field that is wrong or missing, or <see langword="null"/>.</returns>
	public static string? Difference(string status, SshLinuxAccount account)
	{
		ArgumentNullException.ThrowIfNull(status);
		ArgumentNullException.ThrowIfNull(account);
		Dictionary<string, string[]> fields = new(StringComparer.Ordinal);

		foreach (string line in status.Split('\n'))
		{
			if (line.IndexOf(':', StringComparison.Ordinal) is int colon and > 0)
			{
				fields[line[..colon]] = line[(colon + 1)..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			}
		}

		if (!Has("Uid", 4, account.User.ToString(CultureInfo.InvariantCulture)))
		{
			return "Uid";
		}

		if (!Has("Gid", 4, account.Group.ToString(CultureInfo.InvariantCulture)))
		{
			return "Gid";
		}

		if (!fields.TryGetValue("Groups", out string[]? groups) || groups.Length != 0)
		{
			return "Groups";
		}

		// Permitted, effective, inheritable and ambient (capabilities(7)).
		string[] sets = ["CapInh", "CapPrm", "CapEff", "CapAmb"];

		foreach (string set in sets)
		{
			if (!fields.TryGetValue(set, out string[]? bits) || bits is not [var mask] || mask.AsSpan().ContainsAnyExcept('0'))
			{
				return set;
			}
		}

		return Has("NoNewPrivs", 1, "1") ? null : "NoNewPrivs";

		// The four ids are the real, effective, saved and file system one.
		bool Has(string name, int count, string value) =>
			fields.TryGetValue(name, out string[]? values) && values.Length == count && Array.TrueForAll(values, item => item == value);
	}

	// A thread started meanwhile has what the thread that started it has; one that ended is nothing to look at.
	private static bool EveryThreadHas(SshLinuxAccount account)
	{
		int looked = 0;

		foreach (string thread in Directory.GetDirectories(THREADS))
		{
			string status;

			try
			{
				status = File.ReadAllText(Path.Combine(thread, "status"));
			}
			catch (IOException) when (!Directory.Exists(thread))
			{
				continue;
			}

			if (Difference(status, account) is not null)
			{
				return false;
			}

			looked++;
		}

		return looked > 0;
	}

	[LibraryImport("libc", EntryPoint = "setgroups")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int SetGroups(nuint count, ReadOnlySpan<uint> groups);

	[LibraryImport("libc", EntryPoint = "setresgid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int SetGroupIds(uint real, uint effective, uint saved);

	[LibraryImport("libc", EntryPoint = "setresuid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int SetUserIds(uint real, uint effective, uint saved);
}
