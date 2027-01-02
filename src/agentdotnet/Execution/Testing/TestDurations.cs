// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.AgentDotNet.Execution.Projects;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// How long each test project ran the last time, kept in a file of lines of milliseconds, a tab and the project path.
/// </summary>
/// <remarks>The times only order and defer runs, so a file that cannot be read or written is ignored.</remarks>
internal sealed class TestDurations
{
	private readonly string? _path;
	private readonly Dictionary<string, TimeSpan> _times = new(PathResolver.Comparer);
	private bool _changed;

	private TestDurations(string? path)
		=> _path = path;

	public static TestDurations Load(string? path)
	{
		TestDurations durations = new(path);
		try
		{
			foreach (string line in path is not null && File.Exists(path) ? File.ReadAllLines(path) : [])
			{
				int tab = line.IndexOf('\t', StringComparison.Ordinal);
				if (tab > 0 && int.TryParse(line.AsSpan(0, tab), NumberStyles.None, CultureInfo.InvariantCulture, out int milliseconds))
				{
					durations._times[line[(tab + 1)..]] = TimeSpan.FromMilliseconds(milliseconds);
				}
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The runs keep the order of the selection.
		}

		return durations;
	}

	public TimeSpan? Find(string project)
		=> _times.TryGetValue(project, out TimeSpan time) ? time : null;

	public void Record(string project, TimeSpan time)
	{
		_times[project] = time;
		_changed = true;
	}

	public void Save()
	{
		if (_path is null || !_changed)
		{
			return;
		}

		try
		{
			_ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
			File.WriteAllLines(_path, _times.Select(static entry => string.Create(
				CultureInfo.InvariantCulture,
				$"{(int)Math.Min(int.MaxValue, entry.Value.TotalMilliseconds)}\t{entry.Key}")));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The next run has no times and keeps the order of the selection.
		}
	}
}
