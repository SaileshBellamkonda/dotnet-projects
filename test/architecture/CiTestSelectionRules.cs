// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// One test step of the CI workflow: the <c>dotnet-test</c> action with its <c>project</c> and <c>filter</c> inputs, or a direct <c>dotnet test</c> command line of a <c>run</c> script.
/// </summary>
/// <param name="Job">The key of the job below <c>jobs:</c>.</param>
/// <param name="Name">The <c>name:</c> of the step, or <c>(unnamed)</c>.</param>
/// <param name="Project">The test project as the step writes it (after the matrix is expanded), or <see langword="null"/> when the step names none.</param>
/// <param name="Options">The filter options as the step writes them (after the matrix is expanded), or <see langword="null"/> when the step has no filter.</param>
/// <param name="Direct">Whether the step is a direct <c>dotnet test</c> command line and not the action.</param>
/// <param name="Leg">The <c>lab</c> value of the matrix entry that the step was expanded with, or <see langword="null"/> when the step reads no matrix.</param>
internal sealed record WorkflowTestStep(string Job, string Name, string? Project, string? Options, bool Direct, string? Leg = null);

/// <summary>What a filter does to a test class.</summary>
internal enum SelectionVerdict
{
	/// <summary>The filter leaves the class out.</summary>
	NotSelected,

	/// <summary>The filter runs the class.</summary>
	Selected,

	/// <summary>The rule cannot tell: the filter holds an option or a value it does not evaluate.</summary>
	Unjudgeable,
}

/// <summary>The outcome of applying a filter to a test class.</summary>
/// <param name="Verdict">Whether the class is selected.</param>
/// <param name="Reason">Why the filter could not be judged; <see langword="null"/> otherwise.</param>
internal sealed record SelectionResult(SelectionVerdict Verdict, string? Reason = null);

/// <summary>
/// What CI selects from the test projects that hold lab classes: no test step of such a project may run a class of a family that CI never runs (<see cref="CiTimeoutRules.NeverSelectedFamilies"/>).
/// </summary>
/// <remarks>
/// <para>
/// The rule evaluates the filter of each step instead of matching text. A class of the family carries <c>Category=Docker</c>, <c>Category=ContainerLab</c> and <c>Lab=X</c>. The test runner reads the
/// filter as the <c>dotnet-test</c> action passes it (split at white space): repeated <c>--filter-trait</c> options are alternatives, every <c>--filter-not-trait</c> option that matches the class leaves
/// it out, and a filter with no <c>--filter-trait</c> option (or no filter at all) selects everything that no <c>--filter-not-trait</c> option excludes. A step whose filter is <c>${{ matrix.filter }}</c> is
/// judged once per entry of the matrix of its job.
/// </para>
/// <para>
/// The rule judges the steps of the projects in <see cref="LabTestProjects"/> only, because only a class of those projects can carry the traits: a unit-test step without a filter selects everything of a
/// project that has no lab class, which is not a violation. <see cref="FindLabProjectViolations"/> keeps the list true to the sources. A step whose project cannot be resolved, whose filter cannot be
/// resolved or holds an option the rule does not evaluate (<c>--filter-class</c>, a quoted trait value used as an exclusion) is reported, because a rule that skipped it would pass on the step it cannot read.
/// </para>
/// <para>
/// The workflow is read line by line with no YAML package, like <see cref="CiTimeoutRules"/>: a step is a list item below a job's <c>steps:</c> key, its keys sit two columns right of the dash, and the
/// inputs of the action are the keys below <c>with:</c>.
/// </para>
/// </remarks>
internal static partial class CiTestSelectionRules
{
	/// <summary>
	/// The test projects that hold a class with <c>Category=ContainerLab</c> (so also the classes of any family of <see cref="CiTimeoutRules.NeverSelectedFamilies"/>), as the workflow writes their path.
	/// </summary>
	public static readonly ImmutableArray<string> LabTestProjects =
	[
		"test/nettiller/Integration/DTFx/NetTiller.Integration.DTFx.Tests.csproj",
		"test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj",
		"test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj",
	];

	/// <summary>
	/// The end of the <c>uses:</c> value of the test action.
	/// </summary>
	public const string TEST_ACTION = "actions/dotnet-test";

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
			else if (token.StartsWith("--filter", StringComparison.Ordinal) || token.StartsWith("--treenode", StringComparison.Ordinal))
			{
				return new SelectionResult(SelectionVerdict.Unjudgeable, $"the option {token} is not one that this rule evaluates");
			}
		}

		bool Has((string Name, string Value) trait) => traits.Any(own => string.Equals(own.Name, trait.Name, StringComparison.Ordinal) && string.Equals(own.Value, trait.Value, StringComparison.Ordinal));
		bool selected = !excluded.Exists(Has) && (included.Count == 0 || included.Exists(Has));
		return new SelectionResult(selected ? SelectionVerdict.Selected : SelectionVerdict.NotSelected);
	}

	/// <summary>
	/// Reads the test steps of a workflow and expands the entries of the matrix of the job that a step reads.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>The test steps in file order; a step that reads <c>${{ matrix.key }}</c> gives one entry per matrix entry of its job.</returns>
	public static List<WorkflowTestStep> ReadSteps(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		Dictionary<string, WorkflowJob> jobs = CiTimeoutRules.ReadJobs(workflow);
		List<WorkflowTestStep> steps = [];
		foreach (RawStep raw in ReadRawSteps(workflow))
		{
			foreach (WorkflowTestStep step in raw.ToTestSteps())
			{
				if (jobs.TryGetValue(step.Job, out WorkflowJob? job) && job.Matrix.Count > 0 && (MatrixExpression().IsMatch(step.Project ?? string.Empty) || MatrixExpression().IsMatch(step.Options ?? string.Empty)))
				{
					steps.AddRange(job.Matrix.Select(entry => step with
					{
						Project = Substitute(step.Project, entry),
						Options = Substitute(step.Options, entry),
						Leg = entry.GetValueOrDefault("lab", "(unnamed)"),
					}));
				}
				else
				{
					steps.Add(step);
				}
			}
		}

		return steps;
	}

	/// <summary>
	/// Judges the test steps of the lab projects of the repository: none may select a class of a family that CI never runs.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>One message per problem, each starting with the name of the job; empty when no step selects such a class.</returns>
	public static List<string> FindViolations(string workflow) => FindViolations(workflow, LabTestProjects);

	/// <summary>
	/// Judges the test steps of the given projects.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <param name="labProjects">The test projects that hold lab classes, as the workflow writes their path.</param>
	/// <returns>One message per problem, each starting with the name of the job; empty when no step of those projects selects a class of a family that CI never runs.</returns>
	public static List<string> FindViolations(string workflow, IReadOnlyCollection<string> labProjects)
	{
		ArgumentNullException.ThrowIfNull(workflow);
		ArgumentNullException.ThrowIfNull(labProjects);

		List<string> violations = [];
		foreach (WorkflowTestStep step in ReadSteps(workflow))
		{
			string where = Describe(step);
			if (step.Project is not { } project || project.Contains('$', StringComparison.Ordinal))
			{
				violations.Add($"{step.Job}: {where} names {(step.Project is null ? "no test project" : $"the test project '{step.Project}'")}, which this rule cannot resolve, so it cannot tell whether the step runs a lab project");
				continue;
			}

			if (!labProjects.Contains(project, StringComparer.Ordinal))
			{
				continue;
			}

			if (step.Options is { } options && options.Contains('$', StringComparison.Ordinal))
			{
				violations.Add($"{step.Job}: {where} has the filter '{options}', which this rule cannot resolve, so it cannot tell whether the step selects a class of a family that CI never runs");
				continue;
			}

			foreach (string family in CiTimeoutRules.NeverSelectedFamilies)
			{
				SelectionResult result = Evaluate(step.Options, ClassTraits(family));
				if (result.Verdict == SelectionVerdict.Unjudgeable)
				{
					violations.Add($"{step.Job}: {where} has the filter '{step.Options}', which this rule cannot judge: {result.Reason}");
					break;
				}

				if (result.Verdict == SelectionVerdict.Selected)
				{
					violations.Add($"{step.Job}: {where} of {project} has {(string.IsNullOrWhiteSpace(step.Options) ? "no filter" : $"the filter '{step.Options}'")}, which selects a class with Category=Docker, Category=ContainerLab and Lab={family}; add --filter-not-trait Lab={family}");
				}
			}
		}

		return violations;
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
	/// Describes a step for a message.
	/// </summary>
	/// <param name="step">The step.</param>
	/// <returns>The kind of step, its name and its matrix leg.</returns>
	private static string Describe(WorkflowTestStep step) =>
		(step.Direct ? $"the dotnet test command of the step '{step.Name}'" : $"the step '{step.Name}'") + (step.Leg is null ? string.Empty : $" [{step.Leg}]");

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

	/// <summary>
	/// Replaces each <c>${{ matrix.key }}</c> of a value with the value of the entry; an expression whose key the entry lacks stays as written.
	/// </summary>
	/// <param name="value">The value, or <see langword="null"/>.</param>
	/// <param name="entry">The matrix entry.</param>
	/// <returns>The value with the expressions replaced, or <see langword="null"/> when the value is.</returns>
	private static string? Substitute(string? value, Dictionary<string, string> entry) =>
		value is null ? null : MatrixExpression().Replace(value, match => entry.TryGetValue(match.Groups["key"].Value, out string? replacement) ? replacement : match.Value);

	/// <summary>
	/// Removes a trailing comment and one pair of surrounding quotes from the value of a YAML plain or quoted scalar.
	/// </summary>
	/// <param name="value">The text after the colon of a key.</param>
	/// <returns>The scalar.</returns>
	private static string CleanValue(string value)
	{
		string text = value.Trim();
		if (text.Length >= 2 && text[0] is ('"' or '\'') && text[^1] == text[0])
		{
			return text[1..^1];
		}

		return TrailingComment().Replace(text, string.Empty);
	}

	/// <summary>
	/// Reads the steps of every job, with the keys the rule needs.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>One entry per list item below a <c>steps:</c> key.</returns>
	private static List<RawStep> ReadRawSteps(string workflow)
	{
		List<RawStep> steps = [];
		bool inJobs = false;
		bool inSteps = false;
		string? job = null;
		RawStep? step = null;
		int itemIndent = -1;
		int keyIndent = -1;
		string section = string.Empty;

		foreach (string raw in workflow.Split('\n'))
		{
			string line = raw.TrimEnd('\r');
			string trimmed = line.TrimStart();
			if (trimmed.Length == 0 || trimmed[0] == '#')
			{
				continue;
			}

			int indent = line.Length - trimmed.Length;
			if (indent == 0)
			{
				inJobs = trimmed.StartsWith("jobs:", StringComparison.Ordinal);
				job = null;
				inSteps = false;
				step = null;
				continue;
			}

			if (!inJobs)
			{
				continue;
			}

			if (indent == 2 && EntryKey().Match(trimmed) is { Success: true } jobKey && jobKey.Groups["value"].Value.Length == 0)
			{
				job = jobKey.Groups["key"].Value;
				inSteps = false;
				step = null;
				itemIndent = -1;
				continue;
			}

			if (job is null)
			{
				continue;
			}

			if (indent == 4)
			{
				inSteps = trimmed.StartsWith("steps:", StringComparison.Ordinal);
				step = null;
				itemIndent = -1;
				continue;
			}

			if (!inSteps)
			{
				continue;
			}

			if (trimmed.StartsWith("- ", StringComparison.Ordinal) && (itemIndent < 0 || indent == itemIndent))
			{
				itemIndent = indent;
				keyIndent = indent + 2;
				step = new RawStep(job);
				steps.Add(step);
				section = string.Empty;
				trimmed = trimmed[2..].TrimStart();
				indent = keyIndent;
			}

			if (step is null)
			{
				continue;
			}

			if (indent == keyIndent)
			{
				if (EntryKey().Match(trimmed) is not { Success: true } key)
				{
					continue;
				}

				section = key.Groups["key"].Value;
				string value = CleanValue(key.Groups["value"].Value);
				switch (section)
				{
					case "name":
						step.Name = value;
						break;
					case "uses":
						step.Uses = value;
						break;
					case "run" when value.Length > 0 && value[0] is not ('|' or '>'):
						step.RunLines.Add(value);
						break;
					default:
						break;
				}
			}
			else if (indent > keyIndent && section == "with" && EntryKey().Match(trimmed) is { Success: true } input)
			{
				string value = CleanValue(input.Groups["value"].Value);
				switch (input.Groups["key"].Value)
				{
					case "project":
						step.Project = value;
						break;
					case "filter":
						step.Filter = value;
						break;
					default:
						break;
				}
			}
			else if (indent > keyIndent && section == "run")
			{
				step.RunLines.Add(trimmed);
			}
		}

		return steps;
	}

	/// <summary>
	/// Matches <c>key: value</c> (the value may be empty).
	/// </summary>
	/// <returns>The compiled pattern, with the groups <c>key</c> and <c>value</c>.</returns>
	[GeneratedRegex(@"^(?<key>[A-Za-z0-9_-]+):(?:\s+(?<value>.*?))?\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex EntryKey();

	/// <summary>
	/// Matches a comment at the end of a plain scalar: white space, a hash and the rest of the line.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\s+#.*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex TrailingComment();

	/// <summary>
	/// Matches an expression of the matrix, such as <c>${{ matrix.filter }}</c>.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>key</c>.</returns>
	[GeneratedRegex(@"\$\{\{\s*matrix\.(?<key>[A-Za-z0-9_-]+)\s*\}\}", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex MatrixExpression();

	/// <summary>
	/// Matches a <c>dotnet test</c> command and what follows it up to the next shell operator or the end of the line.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>arguments</c>.</returns>
	[GeneratedRegex(@"\bdotnet\s+test\b(?<arguments>[^&|;<>\r\n]*)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex DotnetTestCommand();

	/// <summary>
	/// A step as the line reader sees it, before the matrix is expanded.
	/// </summary>
	/// <param name="job">The key of the job.</param>
	private sealed class RawStep(string job)
	{
		/// <summary>Gets or sets the <c>name:</c> of the step.</summary>
		public string? Name { get; set; }

		/// <summary>Gets or sets the <c>uses:</c> of the step.</summary>
		public string? Uses { get; set; }

		/// <summary>Gets or sets the <c>project</c> input of the step.</summary>
		public string? Project { get; set; }

		/// <summary>Gets or sets the <c>filter</c> input of the step.</summary>
		public string? Filter { get; set; }

		/// <summary>Gets the lines of the <c>run</c> script of the step.</summary>
		public List<string> RunLines { get; } = [];

		/// <summary>
		/// Turns the step into the test steps it holds: one for the test action, one for each <c>dotnet test</c> command of the script.
		/// </summary>
		/// <returns>The test steps; empty when the step runs no test.</returns>
		public IEnumerable<WorkflowTestStep> ToTestSteps()
		{
			string name = Name ?? "(unnamed)";
			if (Uses is { } uses && uses.EndsWith(TEST_ACTION, StringComparison.Ordinal))
			{
				yield return new WorkflowTestStep(job, name, Project, Filter, Direct: false);
			}

			foreach (Match command in DotnetTestCommand().Matches(Joined()))
			{
				string[] arguments = command.Groups["arguments"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
				int project = Array.IndexOf(arguments, "--project");
				string? path = project >= 0 && project + 1 < arguments.Length
					? arguments[project + 1].Trim('"', '\'')
					: arguments.FirstOrDefault(static argument => argument.Trim('"', '\'').EndsWith(".csproj", StringComparison.Ordinal) || argument.Trim('"', '\'').EndsWith(".slnx", StringComparison.Ordinal) || argument.Trim('"', '\'').EndsWith(".sln", StringComparison.Ordinal))?.Trim('"', '\'');
				yield return new WorkflowTestStep(job, name, path, string.Join(' ', FilterArguments(arguments, path)), Direct: true);
			}
		}

		/// <summary>
		/// Picks the arguments of a command that select tests: the filter options with their values, and any argument that holds a shell variable (the rule cannot resolve it).
		/// </summary>
		/// <param name="arguments">The arguments after <c>dotnet test</c>.</param>
		/// <param name="project">The project of the command, which is not a filter argument.</param>
		/// <returns>The arguments in order.</returns>
		private static IEnumerable<string> FilterArguments(string[] arguments, string? project)
		{
			bool value = false;
			foreach (string argument in arguments)
			{
				bool option = argument.StartsWith("--filter", StringComparison.Ordinal) || argument.StartsWith("--treenode", StringComparison.Ordinal);
				bool isProject = project is not null && string.Equals(argument.Trim('"', '\''), project, StringComparison.Ordinal);
				if (option || (value && !argument.StartsWith("--", StringComparison.Ordinal)) || (!isProject && argument.Contains('$', StringComparison.Ordinal)))
				{
					yield return argument;
				}

				value = option;
			}
		}

		/// <summary>
		/// Joins the lines of the script, folding a trailing backslash into the next line.
		/// </summary>
		/// <returns>The script with one line per command.</returns>
		private string Joined() => string.Join('\n', RunLines).Replace("\\\n", " ", StringComparison.Ordinal);
	}
}
