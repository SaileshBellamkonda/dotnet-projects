// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Utils.Processes;

/// <summary>
/// A process below another one, found on Linux. It has to be noted while its ancestors run: once a parent ends, its
/// children move to another one.
/// </summary>
/// <param name="Id">The process identifier.</param>
/// <param name="StartTime">When it started, which tells it from a later process with the same identifier.</param>
internal readonly record struct ProcessDescendant(int Id, ulong StartTime)
{
	/// <summary>Gets a value indicating whether the process still runs.</summary>
	/// <value><see langword="false"/> once it has ended, also while nobody has collected it.</value>
	public bool IsRunning => TryReadStatus(Id, out char state, out _, out ulong startTime) && startTime == StartTime && state is not ('Z' or 'X');

	/// <summary>Finds the descendants of a process.</summary>
	/// <param name="processId">The process.</param>
	/// <returns>The descendants; empty on a system other than Linux.</returns>
	public static IReadOnlyList<ProcessDescendant> Find(int processId)
	{
		if (!OperatingSystem.IsLinux())
		{
			return [];
		}

		Dictionary<int, List<ProcessDescendant>> children = [];
		foreach (string directory in Directory.EnumerateDirectories("/proc"))
		{
			if (int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out int id)
				&& TryReadStatus(id, out _, out int parent, out ulong startTime))
			{
				if (!children.TryGetValue(parent, out List<ProcessDescendant>? siblings))
				{
					children[parent] = siblings = [];
				}

				siblings.Add(new ProcessDescendant(id, startTime));
			}
		}

		List<ProcessDescendant> descendants = [.. children.GetValueOrDefault(processId) ?? []];
		for (int index = 0; index < descendants.Count; index++)
		{
			descendants.AddRange(children.GetValueOrDefault(descendants[index].Id) ?? []);
		}

		return descendants;
	}

	/// <summary>Kills the process unless it has ended.</summary>
	public void Kill()
	{
		if (!OperatingSystem.IsWindows() && IsRunning)
		{
			ProcessSignals.Kill(Id);
		}
	}

	// "id (name) state parent ...": the name may hold spaces and brackets, so the fields are counted from the last bracket.
	private static bool TryReadStatus(int processId, out char state, out int parent, out ulong startTime)
	{
		state = default;
		parent = 0;
		startTime = 0;
		string status;
		try
		{
			status = File.ReadAllText(string.Create(CultureInfo.InvariantCulture, $"/proc/{processId}/stat"));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}

		string[] fields = status[(status.LastIndexOf(')') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (fields.Length < 20)
		{
			return false;
		}

		state = fields[0][0];
		return int.TryParse(fields[1], CultureInfo.InvariantCulture, out parent)
			&& ulong.TryParse(fields[19], CultureInfo.InvariantCulture, out startTime);
	}
}
