// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Makes a build write a SARIF log per project and reads those logs afterwards.
/// </summary>
/// <remarks>
/// Call <see cref="Prepare"/>, add the arguments it returns to the build, then call <see cref="CollectAsync"/>. The folder
/// has to stay from one run to the next, because it records where the logs of projects are.
/// </remarks>
public sealed class SarifCollector
{
	private const string ENTRIES = "*.entry";
	private const string TARGETS = "AgentDotNet.Diagnostics.targets";

	private readonly string _folder;
	private readonly string _configuration;

	/// <summary>
	/// Initializes a new instance of the <see cref="SarifCollector"/> class.
	/// </summary>
	/// <param name="folder">The folder for the records of the builds; it is created when missing.</param>
	/// <param name="configuration">The configuration that is built.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="folder"/> or <paramref name="configuration"/> is blank.</exception>
	public SarifCollector(string folder, string configuration)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folder);
		ArgumentException.ThrowIfNullOrWhiteSpace(configuration);

		_folder = Path.GetFullPath(folder);
		_configuration = configuration;
	}

	private static StringComparer PathComparer =>
		OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

	/// <summary>
	/// Removes the records and the stale logs of the projects, and gets the arguments that make the build write new ones.
	/// </summary>
	/// <param name="projects">The projects that are about to be built.</param>
	/// <returns>The MSBuild arguments to add to the build command.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="projects"/> is <see langword="null"/>.</exception>
	/// <exception cref="IOException">Thrown when a record or a stale log cannot be written or removed.</exception>
	/// <exception cref="UnauthorizedAccessException">Thrown when a record or a stale log may not be written or removed.</exception>
	public IReadOnlyList<string> Prepare(IReadOnlyCollection<ProjectInputs> projects)
	{
		ArgumentNullException.ThrowIfNull(projects);
		string targets = WriteTargets();

		ILookup<string, Entry> entries = ReadEntries();
		foreach (ProjectInputs project in projects)
		{
			foreach (Entry entry in entries[Path.GetFullPath(project.Project)])
			{
				// A deleted log makes the project compile again, also when the change is no input of the compile.
				if (File.Exists(entry.Log) && FindNewerChange(entry.Log, project.ChangedFiles) is not null)
				{
					File.Delete(entry.Log);
				}

				File.Delete(entry.Record);
			}
		}

		return
		[
			"-p:CustomAfterDirectoryBuildTargets=" + Escape(targets),
			"-p:AgentDotNetManifestDir=" + Escape(_folder),
		];
	}

	/// <summary>
	/// Reads the logs of the projects after a build.
	/// </summary>
	/// <param name="projects">The projects whose diagnostics are wanted.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns one result per project and target framework. A project without a record, and
	/// a log that is missing, unreadable or older than a change, has the status <see cref="CheckOutcome.Unknown"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="projects"/> is <see langword="null"/>.</exception>
	public async Task<IReadOnlyList<ProjectDiagnostics>> CollectAsync(IReadOnlyCollection<ProjectInputs> projects, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(projects);

		ILookup<string, Entry> entries = ReadEntries();
		List<ProjectDiagnostics> results = [];
		foreach (ProjectInputs project in projects)
		{
			Entry[] found = [.. entries[Path.GetFullPath(project.Project)].OrderBy(e => e.TargetFramework, StringComparer.Ordinal)];
			if (found.Length == 0)
			{
				results.Add(Unknown(project.Project, targetFramework: null, "The build recorded no SARIF log for this project."));
			}

			foreach (Entry entry in found)
			{
				if (!File.Exists(entry.Log))
				{
					results.Add(Unknown(project.Project, entry.TargetFramework, "The project has no SARIF log."));
				}
				else if (FindNewerChange(entry.Log, project.ChangedFiles) is string changed)
				{
					results.Add(Unknown(project.Project, entry.TargetFramework, $"The SARIF log is older than the change of '{changed}'."));
				}
				else
				{
					results.Add(await SarifReader.ReadAsync(entry.Log, project.Project, entry.TargetFramework, cancellationToken).ConfigureAwait(false));
				}
			}
		}

		return results;
	}

	private static ProjectDiagnostics Unknown(string project, string? targetFramework, string detail) =>
		new() { Project = project, TargetFramework = targetFramework, Status = CheckOutcome.Unknown, Detail = detail };

	private static string? FindNewerChange(string log, IReadOnlyList<string> changedFiles)
	{
		DateTime written = File.GetLastWriteTimeUtc(log);
		foreach (string file in changedFiles)
		{
			if (ChangeTime(file) >= written)
			{
				return file;
			}
		}

		return null;
	}

	private static DateTime ChangeTime(string file)
	{
		if (File.Exists(file))
		{
			return File.GetLastWriteTimeUtc(file);
		}

		// A deleted file has no time of its own; the folder it was removed from has.
		string? folder = Path.GetDirectoryName(Path.GetFullPath(file));
		while (folder is not null && !Directory.Exists(folder))
		{
			folder = Path.GetDirectoryName(folder);
		}

		return folder is null ? DateTime.MaxValue : Directory.GetLastWriteTimeUtc(folder);
	}

	// MSBuild splits a property argument at ';' and ',' and reads '%' as the start of an escape.
	internal static string Escape(string value) =>
		value.Replace("%", "%25", StringComparison.Ordinal)
			.Replace(";", "%3B", StringComparison.Ordinal)
			.Replace(",", "%2C", StringComparison.Ordinal);

	private string WriteTargets()
	{
		Directory.CreateDirectory(_folder);
		using Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(TARGETS)
			?? throw new InvalidOperationException($"The resource '{TARGETS}' is missing.");
		using StreamReader reader = new(resource);
		string content = reader.ReadToEnd();

		// Rewriting an unchanged import would make every project look changed to MSBuild.
		string path = Path.Combine(_folder, TARGETS);
		if (!File.Exists(path) || File.ReadAllText(path) != content)
		{
			File.WriteAllText(path, content);
		}

		return path;
	}

	private ILookup<string, Entry> ReadEntries()
	{
		List<Entry> entries = [];
		if (Directory.Exists(_folder))
		{
			foreach (string path in Directory.EnumerateFiles(_folder, ENTRIES))
			{
				Dictionary<string, string> values = new(StringComparer.Ordinal);
				foreach (string line in File.ReadLines(path))
				{
					int separator = line.IndexOf('=', StringComparison.Ordinal);
					if (separator > 0)
					{
						values[line[..separator]] = line[(separator + 1)..];
					}
				}

				if (values.TryGetValue("project", out string? project)
					&& values.TryGetValue("log", out string? log)
					&& values.TryGetValue("configuration", out string? configuration)
					&& string.Equals(configuration, _configuration, StringComparison.OrdinalIgnoreCase))
				{
					string? framework = values.GetValueOrDefault("framework");
					entries.Add(new Entry(path, Path.GetFullPath(project), string.IsNullOrEmpty(framework) ? null : framework, log));
				}
			}
		}

		return entries.ToLookup(e => e.Project, PathComparer);
	}

	private sealed record Entry(string Record, string Project, string? TargetFramework, string Log);
}
