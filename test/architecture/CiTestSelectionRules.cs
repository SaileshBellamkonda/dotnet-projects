// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>The outcome of applying a filter to a test class.</summary>
/// <param name="Verdict">Whether the class is selected.</param>
/// <param name="Reason">Why the filter could not be judged; <see langword="null"/> otherwise.</param>
internal sealed record SelectionResult(SelectionVerdict Verdict, string? Reason = null);

/// <summary>
/// What CI selects from the test projects that hold lab classes: no test step of such a project may run a class of a family that CI never runs (<see cref="CiTimeoutRules.NeverSelectedFamilies"/>).
/// </summary>
/// <remarks>
/// <para>
/// The rule evaluates the options of each run instead of matching text, per operating system (<see cref="CiConfig.OptionsOf"/>). Repeated <c>--filter-trait</c> options are alternatives, every
/// <c>--filter-not-trait</c> option that matches the class leaves it out, and a filter with no <c>--filter-trait</c> option (or no filter at all) selects everything that no <c>--filter-not-trait</c> option excludes.
/// </para>
/// <para>
/// The Gated rule judges the runs of the projects in <see cref="LabTestProjects"/> only, because only a class of those projects can carry the traits. A filter with an option the rule does not evaluate is reported.
/// </para>
/// </remarks>
internal static partial class CiTestSelectionRules
{
	/// <summary>
	/// The test projects that hold a class with <c>Category=ContainerLab</c> (so also the classes of any family of <see cref="CiTimeoutRules.NeverSelectedFamilies"/>), as the config writes their path.
	/// </summary>
	public static readonly ImmutableArray<string> LabTestProjects =
	[
		"test/nettiller/Integration/DTFx/NetTiller.Integration.DTFx.Tests.csproj",
		"test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj",
		"test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj",
		"test/nettiller/Protocol/NetConf/Live/NetTiller.Protocol.NetConf.Live.Tests.csproj",
		"test/nettiller/Protocol/RestConf/Live/NetTiller.Protocol.RestConf.Live.Tests.csproj",
	];

	/// <summary>
	/// The option that leaves out the cases that have a test but no implementation yet.
	/// </summary>
	public const string PENDING_EXCLUSION = "--filter-not-trait Category=Pending";

	/// <summary>
	/// The folder of the SSH test projects, whose test steps must hold <see cref="PENDING_EXCLUSION"/>.
	/// </summary>
	public const string SSH_TEST_FOLDER = "test/ssh/";

	// The command-line tool of the SSH libraries is tested with the other tools, and is one of the SSH test projects all the same.
	private const string SSH_TOOL_TEST_FOLDER = "test/apps/Cli/Ssh/";

	// The categories whose tests start Linux containers.
	private static readonly string[] _containerCategories = ["Docker", "ContainerLab"];

	// A filter on classes or methods only narrows what the trait filters select, so judging without it never misses a class.
	private static readonly string[] _narrowingOptions = ["--filter-class", "--filter-not-class", "--filter-method", "--filter-not-method"];

	/// <summary>
	/// Gets the traits of a class of a lab family that CI never runs.
	/// </summary>
	/// <param name="family">The value of the <c>Lab</c> trait.</param>
	/// <returns>The name and value of each trait: <c>Category=Docker</c>, <c>Category=ContainerLab</c> and <c>Lab=family</c>.</returns>
	public static (string Name, string Value)[] ClassTraits(string family)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(family);

		return [("Category", "Docker"), ("Category", "ContainerLab"), ("Lab", family)];
	}

	/// <summary>
	/// Applies the filter options of a step to a class with the given traits.
	/// </summary>
	/// <param name="options">The filter options as the step writes them, or <see langword="null"/> or empty for a step without a filter.</param>
	/// <param name="traits">The traits of the class; a name may occur more than once.</param>
	/// <returns>
	/// <see cref="SelectionVerdict.Selected"/> when the runner would run the class, <see cref="SelectionVerdict.NotSelected"/> when it would not, and <see cref="SelectionVerdict.Unjudgeable"/> when an option is
	/// one the rule does not evaluate. A quoted value of <c>--filter-not-trait</c> is never taken as an exclusion, so a filter that relies on it selects the class.
	/// </returns>
	public static SelectionResult Evaluate(string? options, IReadOnlyCollection<(string Name, string Value)> traits)
	{
		ArgumentNullException.ThrowIfNull(traits);

		List<(string Name, string Value)> included = [];
		List<(string Name, string Value)> excluded = [];
		string[] tokens = (options ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		for (int index = 0; index < tokens.Length; index++)
		{
			string token = tokens[index];
			bool include = string.Equals(token, "--filter-trait", StringComparison.Ordinal);
			if (include || string.Equals(token, "--filter-not-trait", StringComparison.Ordinal))
			{
				if (index + 1 >= tokens.Length)
				{
					return new SelectionResult(SelectionVerdict.Unjudgeable, $"the option {token} has no value");
				}

				string value = tokens[++index];
				bool quoted = value[0] is '"' or '\'';
				string pair = value.Trim('"', '\'');
				int equals = pair.IndexOf('=', StringComparison.Ordinal);
				if (equals <= 0)
				{
					return new SelectionResult(SelectionVerdict.Unjudgeable, $"the value '{value}' of {token} is not Name=Value");
				}

				(string Name, string Value) trait = (pair[..equals], pair[(equals + 1)..]);
				if (include)
				{
					included.Add(trait);
				}
				else if (!quoted)
				{
					excluded.Add(trait);
				}
			}
			else if ((token.StartsWith("--filter", StringComparison.Ordinal) && !_narrowingOptions.Contains(token, StringComparer.Ordinal)) || token.StartsWith("--treenode", StringComparison.Ordinal))
			{
				return new SelectionResult(SelectionVerdict.Unjudgeable, $"the option {token} is not one that this rule evaluates");
			}
		}

		bool Has((string Name, string Value) trait) => traits.Any(own => string.Equals(own.Name, trait.Name, StringComparison.Ordinal) && string.Equals(own.Value, trait.Value, StringComparison.Ordinal));
		bool selected = !excluded.Exists(Has) && (included.Count == 0 || included.Exists(Has));
		return new SelectionResult(selected ? SelectionVerdict.Selected : SelectionVerdict.NotSelected);
	}

	/// <summary>
	/// Judges the test runs of the lab projects of the repository: none may select a class of a family that CI never runs.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <returns>One message per problem, each starting with the id of the group.</returns>
	public static List<string> FindViolations(CiConfig config) => FindViolations(config, LabTestProjects);

	/// <summary>
	/// Judges the test runs of the given projects.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <param name="labProjects">The test projects that hold lab classes, as the config writes their path.</param>
	/// <returns>One message per problem, each starting with the id of the group.</returns>
	public static List<string> FindViolations(CiConfig config, IReadOnlyCollection<string> labProjects)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(labProjects);

		List<string> violations = [];
		foreach ((CiGroup group, CiRun run) in config.Runs.Where(pair => pair.Run.IsTest && labProjects.Contains(pair.Run.Project!, StringComparer.Ordinal)))
		{
			foreach (string os in group.OsOf(run))
			{
				string options = CiConfig.OptionsOf(group, run, os);
				foreach (string family in CiTimeoutRules.NeverSelectedFamilies)
				{
					SelectionResult result = Evaluate(options, ClassTraits(family));
					if (result.Verdict == SelectionVerdict.Unjudgeable)
					{
						violations.Add($"{group.Id}: the run '{run.Title}' on {os} has the filter '{options}', which this rule cannot judge: {result.Reason}");
					}
					else if (result.Verdict == SelectionVerdict.Selected)
					{
						violations.Add($"{group.Id}: the run '{run.Title}' of {run.Project} on {os} has {(options.Length == 0 ? "no filter" : $"the filter '{options}'")}, which selects a class with Category=Docker, Category=ContainerLab and Lab={family}; add --filter-not-trait Lab={family}");
					}
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Judges the Windows runs. A hosted Windows runner cannot run Linux containers itself, so no run may select a class of
	/// the categories Docker or ContainerLab there, unless its group names a Berth runtime for Linux containers. Such a group
	/// may run the Docker category, ContainerLab's own tests included, but no lab tier: the tiers manage their images with a
	/// client of the engine that the Windows host reaches itself.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <param name="script">The text of the script that runs a group.</param>
	/// <returns>One message per problem.</returns>
	public static List<string> FindWindowsContainerViolations(CiConfig config, string script)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(script);

		List<string> violations = [];
		if (!script.Contains(CiConfig.WINDOWS_EXCLUSION_LINE, StringComparison.Ordinal))
		{
			violations.Add($"{CiConfig.SCRIPT_PATH}: does not leave the categories Docker and ContainerLab out on Windows");
		}

		foreach ((CiGroup group, CiRun run) in config.Runs.Where(static pair => pair.Run.IsTest && pair.Group.Runtimes.IsEmpty && pair.Group.OsOf(pair.Run).Contains(CiConfig.WINDOWS)))
		{
			string options = CiConfig.OptionsOf(group, run, CiConfig.WINDOWS);
			bool asksForLab = run.Filter.Contains("--filter-trait Category=ContainerLab", StringComparison.Ordinal)
				|| run.Filter.Contains("--filter-trait Lab=", StringComparison.Ordinal);
			bool asksForDocker = run.Filter.Contains("--filter-trait Category=Docker", StringComparison.Ordinal);
			bool refused = group.WindowsRuntime is null
				? asksForLab || asksForDocker || _containerCategories.Any(category => Evaluate(options, [("Category", category)]).Verdict != SelectionVerdict.NotSelected)
				: asksForLab || (LabTestProjects.Contains(run.Project!, StringComparer.Ordinal)
					&& Evaluate(options, [("Category", "Docker"), ("Category", "ContainerLab")]).Verdict != SelectionVerdict.NotSelected);
			if (refused)
			{
				violations.Add($"{group.Id}: the run '{run.Title}' runs on Windows with the filter '{run.Filter}', which needs Linux containers that the Windows job does not have; limit it to \"os\": [\"linux\"]");
			}
		}

		return violations;
	}

	/// <summary>
	/// Names the lines of a workflow that run <c>dotnet test</c> themselves, past the config and the rules that read it.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>The lines.</returns>
	public static List<string> FindDirectTestCommands(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		return [.. workflow.Split('\n').Select(static line => line.Trim()).Where(static line => !line.StartsWith('#') && line.Contains("dotnet test ", StringComparison.Ordinal))];
	}

	/// <summary>
	/// Tells whether a test project is one of the SSH product: a library's, or the command-line tool's.
	/// </summary>
	/// <param name="project">The path of the project from the root of the repository, with forward slashes.</param>
	/// <returns><see langword="true"/> for such a project.</returns>
	public static bool IsSshTestProject(string project)
	{
		ArgumentNullException.ThrowIfNull(project);

		return project.StartsWith(SSH_TEST_FOLDER, StringComparison.Ordinal) || project.StartsWith(SSH_TOOL_TEST_FOLDER, StringComparison.Ordinal);
	}

	/// <summary>
	/// Judges the test runs of the SSH test projects: each must leave out the pending cases.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <returns>One message per run without <see cref="PENDING_EXCLUSION"/>, each starting with the id of the group.</returns>
	public static List<string> FindPendingViolations(CiConfig config)
	{
		ArgumentNullException.ThrowIfNull(config);

		return
		[
			.. config.Runs
				.Where(static pair => pair.Run.IsTest && IsSshTestProject(pair.Run.Project!) && !ExcludesPending(pair.Run.Filter))
				.Select(static pair => $"{pair.Group.Id}: the run '{pair.Run.Title}' of {pair.Run.Project} does not leave out the cases that are not implemented yet; add {PENDING_EXCLUSION}"),
		];
	}

	/// <summary>
	/// Compares <see cref="LabTestProjects"/> with the sources: every test project that has a class with the trait attribute for the category <c>ContainerLab</c> must be listed, and every listed project must have one.
	/// The attribute is looked for in the syntax tree, so the same text in a comment or a string does not count.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <returns>One message per project or file that disagrees with the list; empty when the list is true to the sources.</returns>
	public static List<string> FindLabProjectViolations(string repositoryRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		IReadOnlyList<string> files = RepositoryFiles.Enumerate(repositoryRoot, "test");
		Dictionary<string, string> projectOfDirectory = new(StringComparer.Ordinal);
		foreach (string project in files.Where(static file => file.EndsWith(".csproj", StringComparison.Ordinal)))
		{
			_ = projectOfDirectory.TryAdd(DirectoryOf(project), project);
		}

		List<string> violations = [];
		HashSet<string> found = new(StringComparer.Ordinal);
		foreach (string file in files.Where(static file => file.EndsWith(".cs", StringComparison.Ordinal)))
		{
			string? text = RepositoryFiles.ReadText(repositoryRoot, file);
			if (text is null || !text.Contains("ContainerLab", StringComparison.Ordinal) || !HasContainerLabTrait(text))
			{
				continue;
			}

			string? project = null;
			for (string directory = DirectoryOf(file); directory.Length > 0 && project is null; directory = DirectoryOf(directory))
			{
				_ = projectOfDirectory.TryGetValue(directory, out project);
			}

			if (project is null)
			{
				violations.Add($"{file}: carries Category=ContainerLab but belongs to no test project");
			}
			else if (found.Add(project) && !LabTestProjects.Contains(project, StringComparer.Ordinal))
			{
				violations.Add($"{project}: has a class with Category=ContainerLab ({file}) but is not in {nameof(CiTestSelectionRules)}.{nameof(LabTestProjects)}, so the selection rule would not judge its steps");
			}
		}

		violations.AddRange(LabTestProjects
			.Where(project => !found.Contains(project))
			.Select(project => $"{project}: is in {nameof(CiTestSelectionRules)}.{nameof(LabTestProjects)} but no class of it carries Category=ContainerLab, or the project does not exist"));
		return violations;
	}

	/// <summary>
	/// Reports whether a C# source has an attribute <c>Trait</c> with the arguments <c>"Category"</c> and <c>"ContainerLab"</c>.
	/// </summary>
	/// <param name="text">The source text.</param>
	/// <returns><see langword="true"/> when the syntax tree holds such an attribute; the same words in a comment or a string do not count.</returns>
	public static bool HasContainerLabTrait(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return CSharpSourceFile.Parse("(source)", text).Tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>().Any(static attribute =>
			attribute.Name.ToString() is "Trait" or "TraitAttribute" or "Xunit.Trait" or "Xunit.TraitAttribute"
			&& attribute.ArgumentList?.Arguments is { Count: 2 } arguments
			&& arguments[0].Expression is LiteralExpressionSyntax { Token.ValueText: "Category" }
			&& arguments[1].Expression is LiteralExpressionSyntax { Token.ValueText: "ContainerLab" });
	}

	/// <summary>
	/// Reports whether the options hold the two words of <see cref="PENDING_EXCLUSION"/> next to each other.
	/// </summary>
	/// <param name="options">The filter options, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when they do; a quoted value does not count, because the quotes would reach the runner.</returns>
	private static bool ExcludesPending(string? options) =>
		$" {string.Join(' ', (options ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))} ".Contains($" {PENDING_EXCLUSION} ", StringComparison.Ordinal);

	/// <summary>
	/// Gets the directory part of a repository-relative path.
	/// </summary>
	/// <param name="path">The path with forward slashes.</param>
	/// <returns>The path up to the last slash, or an empty string for a path without one.</returns>
	private static string DirectoryOf(string path)
	{
		int slash = path.LastIndexOf('/');
		return slash < 0 ? string.Empty : path[..slash];
	}
}
