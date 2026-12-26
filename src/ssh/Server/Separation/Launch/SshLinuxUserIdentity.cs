// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Makes this process one of an account for good, and proves it.</summary>
/// <remarks>
/// <para>
/// setgroups(2), setresgid(2) and setresuid(2) are called as the functions of the C library, which change every thread of
/// the process (nptl(7)). The process is then made not dumpable (prctl(2), PR_SET_DUMPABLE). The proof reads
/// <c>/proc/self/task/*/status</c> (proc(5)) and asks for root again. An account with user id 0 keeps root; only its
/// groups are set. A change of identity clears the signal for the death of the parent, so it is asked for afterwards.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static partial class SshLinuxUserIdentity
{
	// linux/prctl.h.
	private const int PR_SET_DUMPABLE = 4;

	// "Leave this id as it is" of setresuid(2).
	private const uint UNCHANGED = uint.MaxValue;

	/// <summary>Takes the identity of an account.</summary>
	/// <param name="user">The user id.</param>
	/// <param name="groups">The group ids, the primary one first.</param>
	/// <returns><see langword="true"/> when the identity was taken and proven; otherwise the process has to end.</returns>
	public static bool TryTake(uint user, IReadOnlyList<uint> groups)
	{
		ArgumentNullException.ThrowIfNull(groups);

		if (user == UNCHANGED || groups.Count == 0 || groups.Contains(UNCHANGED))
		{
			return false;
		}

		uint group = groups[0];
		uint[] all = [.. groups];

		if (SetGroups((nuint)all.Length, all) != 0
			|| SetGroupIds(group, group, group) != 0
			|| SetUserIds(user, user, user) != 0
			|| SshSeparationNative.ProcessControl(PR_SET_DUMPABLE, 0, 0, 0, 0) != 0)
		{
			return false;
		}

		try
		{
			// Should one of the calls for root succeed, the process ends anyway.
			return EveryThreadHas(user, group, all)
				&& (user == 0 || (SetUserIds(UNCHANGED, 0, UNCHANGED) != 0 && (group == 0 || SetGroupIds(UNCHANGED, 0, UNCHANGED) != 0)));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static bool EveryThreadHas(uint user, uint group, uint[] groups)
	{
		HashSet<string> expected = [.. groups.Select(static id => id.ToString(CultureInfo.InvariantCulture))];
		int looked = 0;

		foreach (string thread in Directory.GetDirectories("/proc/self/task"))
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

			Dictionary<string, string[]> fields = new(StringComparer.Ordinal);

			foreach (string line in status.Split('\n'))
			{
				if (line.IndexOf(':', StringComparison.Ordinal) is int colon and > 0)
				{
					fields[line[..colon]] = line[(colon + 1)..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
				}
			}

			// The four ids are the real, effective, saved and file system one.
			if (!AllAre("Uid", user) || !AllAre("Gid", group)
				|| !fields.TryGetValue("Groups", out string[]? listed) || !expected.SetEquals(listed)
				|| (user != 0 && !NoCapability()))
			{
				return false;
			}

			looked++;

			bool AllAre(string name, uint id) =>
				fields.TryGetValue(name, out string[]? values) && values.Length == 4
				&& Array.TrueForAll(values, value => value == id.ToString(CultureInfo.InvariantCulture));

			// Permitted, effective, inheritable and ambient (capabilities(7)).
			bool NoCapability() => Array.TrueForAll(
				["CapInh", "CapPrm", "CapEff", "CapAmb"],
				set => fields.TryGetValue(set, out string[]? bits) && bits is [var mask] && !mask.AsSpan().ContainsAnyExcept('0'));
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
