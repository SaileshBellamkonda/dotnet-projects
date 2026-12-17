// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

internal static partial class CiTestSelectionRules
{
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
