// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security;
using System.Text;

using GoldBull.AgentDotNet.Execution.Check;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Settings;

namespace GoldBull.AgentDotNet.Execution.Init;

/// <summary>
/// Adds AgentDotNet to a workspace: the package references of chosen projects and, on request, Claude Code files.
/// </summary>
/// <remarks>
/// <para>
/// Every file is prepared before the first one is written, so a problem leaves the workspace as it was. A second run with
/// the same request writes nothing.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first initialization.
/// </para>
/// </remarks>
public static class InitService
{
	private const string ANALYZERS = "GoldBull.AgentDotNet.Analyzers";
	private const string ANNOTATIONS = "GoldBull.AgentDotNet.Annotations";
	private const int MAX_LISTED = 50;

	/// <summary>
	/// Initializes a workspace.
	/// </summary>
	/// <param name="request">What to add.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public static async Task<InitReport> InitAsync(InitRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		WorkspaceSolution workspace = await WorkspaceSolution.FindAsync(request.Directory, request.SolutionPath, cancellationToken).ConfigureAwait(false);
		if (workspace.Root is not string root)
		{
			return NotRun(workspace.Problem!);
		}

		if (request.SolutionPath is not null && workspace.Solution is null)
		{
			return NotRun(workspace.Problem!);
		}

		if (request.Projects.Count == 0)
		{
			return workspace.Solution is string solution ? List(root, solution) : NotRun(workspace.Problem!);
		}

		Plan plan = new(root);
		string directory = WorkspacePath.Resolve(Path.GetFullPath(request.Directory), Path.GetFullPath(request.Directory));
		List<string> problems = [];
		List<string> projects = [];
		foreach (string given in request.Projects)
		{
			if (!WorkspacePath.TryResolveWithin(root, Path.GetFullPath(given, directory), out string? project))
			{
				problems.Add($"'{given}' is outside the workspace.");
			}
			else if (!project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || !File.Exists(project))
			{
				problems.Add($"'{given}' is not a C# project file.");
			}
			else if (!projects.Contains(project, PathResolver.Comparer))
			{
				projects.Add(project);
			}
		}

		if (problems.Count == 0)
		{
			await AddReferencesAsync(plan, request, projects, problems, cancellationToken).ConfigureAwait(false);
		}

		if (problems.Count == 0 && (request.ClaudeHooks || request.ClaudeSkill))
		{
			string? solution = request.SolutionPath is null ? null : Relative(root, workspace.Solution!);
			await AddClaudeFilesAsync(plan, request, ClaudeFiles.CheckOptions(request.Settings, solution), problems, cancellationToken).ConfigureAwait(false);
		}

		if (problems.Count > 0)
		{
			return new InitReport { Outcome = InitOutcome.NotRun, Problems = [.. problems.Select(Clean)] };
		}

		foreach ((string path, byte[] content) in plan.Files)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			await File.WriteAllBytesAsync(path, content, cancellationToken).ConfigureAwait(false);
		}

		return new InitReport
		{
			Outcome = InitOutcome.Completed,
			ChangedFiles = [.. plan.Files.Select(file => Relative(root, file.Path))],
			Notes = plan.Notes,
		};
	}

	private static async Task AddReferencesAsync(
		Plan plan,
		InitRequest request,
		List<string> projects,
		List<string> problems,
		CancellationToken cancellationToken)
	{
		string[] packages = request.Annotations ? [ANALYZERS, ANNOTATIONS] : [ANALYZERS];
		string version = SecurityElement.Escape(request.Version)!;
		Dictionary<string, SortedSet<string>> versions = new(PathResolver.Comparer);
		foreach (string project in projects)
		{
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				PackageFacts facts = PackageFacts.Read(project);
				string[] missing = [.. packages.Where(package => !facts.References.Contains(package))];
				if (facts.ManagesVersionsCentrally)
				{
					string[] unversioned = [.. packages.Where(package => !facts.Versions.Contains(package))];
					if (unversioned.Length > 0)
					{
						if (facts.VersionsFile is null || !File.Exists(facts.VersionsFile)
							|| !WorkspacePath.TryResolveWithin(plan.Root, facts.VersionsFile, out string? file))
						{
							problems.Add($"'{Relative(plan.Root, project)}' manages versions centrally, but has no Directory.Packages.props inside the workspace.");
							continue;
						}

						if (!versions.TryGetValue(file, out SortedSet<string>? added))
						{
							added = new SortedSet<string>(StringComparer.Ordinal);
							versions.Add(file, added);
						}

						added.UnionWith(unversioned);
					}
				}

				if (missing.Length == 0)
				{
					continue;
				}

				string versionText = facts.ManagesVersionsCentrally ? string.Empty : $" Version=\"{version}\"";
				await AppendAsync(
					plan,
					project,
					[.. missing.Select(package => $"<PackageReference Include=\"{package}\"{versionText} PrivateAssets=\"all\" />")],
					cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not OperationCanceledException)
			{
				problems.Add($"'{Relative(plan.Root, project)}' could not be changed: {exception.Message}");
			}
		}

		foreach ((string file, SortedSet<string> added) in versions)
		{
			try
			{
				await AppendAsync(
					plan,
					file,
					[.. added.Select(package => $"<PackageVersion Include=\"{package}\" Version=\"{version}\" />")],
					cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not OperationCanceledException)
			{
				problems.Add($"'{Relative(plan.Root, file)}' could not be changed: {exception.Message}");
			}
		}
	}

	private static async Task AppendAsync(Plan plan, string path, string[] elements, CancellationToken cancellationToken)
	{
		TextFile current = await TextFile.ReadAsync(path, cancellationToken).ConfigureAwait(false);
		TextFile changed = current with { Text = ProjectFileEditor.Append(current.Text, current.NewLine, elements) };
		plan.Files.Add((path, changed.ToBytes()));
	}

	private static async Task AddClaudeFilesAsync(
		Plan plan,
		InitRequest request,
		string[] options,
		List<string> problems,
		CancellationToken cancellationToken)
	{
		if (request.ClaudeHooks)
		{
			try
			{
				string path = Inside(plan.Root, ".claude/settings.json");
				TextFile? current = File.Exists(path) ? await TextFile.ReadAsync(path, cancellationToken).ConfigureAwait(false) : null;
				if (ClaudeFiles.MergeSettings(current, options) is TextFile merged)
				{
					if (current is not null)
					{
						plan.Files.Add((Inside(plan.Root, ".claude/settings.json.bak"), current.ToBytes()));
					}

					plan.Files.Add((path, merged.ToBytes()));
				}
			}
			catch (Exception exception) when (exception is not OperationCanceledException)
			{
				problems.Add($"'.claude/settings.json' could not be merged: {exception.Message}");
			}
		}

		if (request.ClaudeSkill)
		{
			try
			{
				string path = Inside(plan.Root, ".claude/skills/agentdotnet/SKILL.md");
				string skill = ClaudeFiles.Skill(options);
				string? current = File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : null;
				if (current?.ReplaceLineEndings("\n") != skill)
				{
					if (current is null || request.Force)
					{
						plan.Files.Add((path, new UTF8Encoding(false).GetBytes(skill)));
					}
					else
					{
						plan.Notes.Add("'.claude/skills/agentdotnet/SKILL.md' exists with other content and was kept; --force replaces it.");
					}
				}
			}
			catch (Exception exception) when (exception is not OperationCanceledException)
			{
				problems.Add($"'.claude/skills/agentdotnet/SKILL.md' could not be written: {exception.Message}");
			}
		}
	}

	private static string Inside(string root, string relative)
		=> WorkspacePath.TryResolveWithin(root, relative, out string? path)
			? path
			: throw new InvalidDataException($"'{relative}' leads outside the workspace.");

	private static InitReport List(string root, string solution)
	{
		string[] projects;
		try
		{
			projects = [.. SolutionProjectReader.Read(solution).Select(project => Relative(root, project)).Order(StringComparer.Ordinal)];
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return NotRun("The solution could not be read: " + exception.Message);
		}

		return new InitReport
		{
			Outcome = InitOutcome.Listed,
			Projects = [.. projects.Take(MAX_LISTED).Select(Clean)],
			OmittedProjects = Math.Max(0, projects.Length - MAX_LISTED),
		};
	}

	private static InitReport NotRun(string problem) => new() { Outcome = InitOutcome.NotRun, Problems = [Clean(problem)] };

	private static string Clean(string text) => SecretRedactor.Redact(text.ReplaceLineEndings(" "));

	private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

	private sealed class Plan(string root)
	{
		public string Root { get; } = root;

		public List<(string Path, byte[] Content)> Files { get; } = [];

		public List<string> Notes { get; } = [];
	}
}
