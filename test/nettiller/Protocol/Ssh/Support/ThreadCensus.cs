// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Counts the threads of this process by name, to show that a teardown left none behind.
/// </summary>
/// <remarks>Reads <c>/proc/self/task</c>, so it works on Linux only; elsewhere <see cref="IsSupported"/> is <see langword="false"/> and the scenarios check the threads they hold a reference to instead.</remarks>
internal static class ThreadCensus
{
	private const string TASK_DIRECTORY = "/proc/self/task";

	/// <summary>Gets whether threads can be listed by name on this platform.</summary>
	/// <value><see langword="true"/> on Linux.</value>
	internal static bool IsSupported => Directory.Exists(TASK_DIRECTORY);

	/// <summary>Counts the threads whose name starts with a prefix.</summary>
	/// <param name="prefix">The prefix; the kernel keeps 15 characters of a thread name.</param>
	/// <returns>The number of live threads.</returns>
	internal static int CountNamed(string prefix)
	{
		int count = 0;
		foreach (string task in Directory.EnumerateDirectories(TASK_DIRECTORY))
		{
			try
			{
				if (File.ReadAllText(Path.Combine(task, "comm")).StartsWith(prefix, StringComparison.Ordinal))
				{
					count++;
				}
			}
			catch (IOException)
			{
				// The thread ended between the listing and the read.
			}
		}

		return count;
	}
}
