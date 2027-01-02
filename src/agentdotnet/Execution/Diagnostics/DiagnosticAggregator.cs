// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Turns a check result into a compact, stable and safe report.
/// </summary>
public static class DiagnosticAggregator
{
	private const string ELLIPSIS = "...";
	private const int MAX_OTHER_PROJECTS = 4;

	private static bool IgnoresCase => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

	/// <summary>
	/// Removes duplicates, groups by id and message, orders, caps and redacts the diagnostics of a result.
	/// </summary>
	/// <param name="result">The result, with the diagnostics of the projects and of the build log.</param>
	/// <param name="limits">How large the report may be, or <see langword="null"/> for the defaults.</param>
	/// <returns>The report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="result"/> is <see langword="null"/>.</exception>
	public static DiagnosticReport Aggregate(CheckResult result, AggregationLimits? limits = null)
	{
		ArgumentNullException.ThrowIfNull(result);
		AggregationLimits caps = limits ?? new AggregationLimits();

		List<Merged> merged = Merge(result.Projects.SelectMany(p => p.Diagnostics).Concat(result.Diagnostics));
		DiagnosticGroup[] groups =
		[
			.. merged
				.Where(m => m.Severity != BuildSeverity.Info)
				.GroupBy(m => (m.Id, m.Message))
				.Select(g => Group(g.Key.Id, g.Key.Message, [.. g], caps))
				.OrderByDescending(g => g.Severity)
				.ThenBy(g => g.Id, StringComparer.Ordinal)
				.ThenBy(g => g.Locations[0].File ?? g.Locations[0].Project, StringComparer.Ordinal)
				.ThenBy(g => g.Locations[0].Line)
				.ThenBy(g => g.Message, StringComparer.Ordinal),
		];

		// Grouped by the whole reason, before it is cut, so that two reasons with one beginning stay apart.
		(ProjectProblem Problem, int Projects)[] problems =
		[
			.. result.Projects
				.Where(p => p.Status is CheckOutcome.Unknown or CheckOutcome.NotRun)
				.OrderBy(p => p.Project, StringComparer.Ordinal)
				.ThenBy(p => p.TargetFramework, StringComparer.Ordinal)
				.GroupBy(p => (p.Status, Detail: p.Detail is null ? null : Line(p.Detail)))
				.Select(group => Problem(group.Key.Status, group.Key.Detail, [.. group], caps)),
		];

		return new DiagnosticReport
		{
			Outcome = result.Outcome,
			Detail = result.Detail is null ? null : SecretRedactor.Redact(result.Detail),
			Groups = [.. groups.Take(caps.MaxGroups)],
			OmittedGroups = Math.Max(0, groups.Length - caps.MaxGroups),
			OmittedInformation = merged.Count(m => m.Severity == BuildSeverity.Info),
			Problems = [.. problems.Take(caps.MaxGroups).Select(static entry => entry.Problem)],
			OmittedProblems = problems.Skip(caps.MaxGroups).Sum(static entry => entry.Projects),
		};
	}

	private static (ProjectProblem Problem, int Projects) Problem(CheckOutcome status, string? detail, ProjectDiagnostics[] entries, AggregationLimits caps)
	{
		string[] projects = [.. entries.Select(static entry => Line(entry.Project)).Distinct(StringComparer.Ordinal)];
		string?[] frameworks = [.. entries.Select(static entry => entry.TargetFramework).Distinct(StringComparer.Ordinal)];
		ProjectProblem problem = new()
		{
			Project = projects[0],
			TargetFramework = frameworks.Length == 1 ? frameworks[0] : null,
			Status = status,
			Detail = detail is null ? null : Cut(detail, caps.MaxMessageLength),
			Count = projects.Length,
			OtherProjects = [.. projects.Skip(1).Take(MAX_OTHER_PROJECTS)],
		};
		return (problem, projects.Length);
	}

	private static List<Merged> Merge(IEnumerable<BuildDiagnostic> diagnostics)
	{
		Dictionary<(string, string?, int?, int?, string, string?), Merged> merged = [];
		foreach (BuildDiagnostic diagnostic in diagnostics)
		{
			string id = Line(diagnostic.Id);
			string message = SplitHelpLink(Line(diagnostic.Message), out Uri? appended);
			string? file = diagnostic.File is null ? null : Line(diagnostic.File);
			string? project = diagnostic.Project is null ? null : Line(diagnostic.Project);

			// Without a file only the project tells two places apart.
			(string, string?, int?, int?, string, string?) key = (id, Comparable(file), diagnostic.Line, diagnostic.Column, message, file is null ? Comparable(project) : null);
			if (!merged.TryGetValue(key, out Merged? entry))
			{
				entry = new Merged(id, message, file, diagnostic.Line, diagnostic.Column);
				merged.Add(key, entry);
			}

			entry.Severity = (BuildSeverity)Math.Max((int)entry.Severity, (int)diagnostic.Severity);
			entry.FixHint ??= diagnostic.FixHint is null ? null : Line(diagnostic.FixHint);
			entry.HelpLink ??= Safe(diagnostic.HelpLink ?? appended);
			if (project is not null && (entry.Project is null || string.CompareOrdinal(project, entry.Project) < 0))
			{
				entry.Project = project;
			}

			if (diagnostic.TargetFramework is not null)
			{
				entry.TargetFrameworks.Add(Line(diagnostic.TargetFramework));
			}
		}

		return [.. merged.Values];
	}

	private static DiagnosticGroup Group(string id, string message, Merged[] entries, AggregationLimits caps)
	{
		Merged[] ordered =
		[
			.. entries
				.OrderBy(e => e.File ?? e.Project, StringComparer.Ordinal)
				.ThenBy(e => e.Line)
				.ThenBy(e => e.Column)
				.ThenBy(e => e.Project, StringComparer.Ordinal),
		];
		string? hint = ordered.Select(e => e.FixHint).FirstOrDefault(h => h is not null) ?? FixHintCatalog.Find(id);
		return new DiagnosticGroup
		{
			Id = id,
			Severity = ordered.Max(e => e.Severity),
			Message = Cut(message, caps.MaxMessageLength),
			FixHint = hint is null ? null : Cut(hint, caps.MaxMessageLength),
			HelpLink = ordered.Select(e => e.HelpLink).FirstOrDefault(l => l is not null),
			Locations =
			[
				.. ordered.Take(caps.MaxLocations).Select(e => new DiagnosticLocation
				{
					File = e.File,
					Line = e.Line,
					Column = e.Column,
					Project = e.Project,
					TargetFrameworks = [.. e.TargetFrameworks],
				}),
			],
			OmittedLocations = Math.Max(0, ordered.Length - caps.MaxLocations),
		};
	}

	private static string Line(string text) =>
		SecretRedactor.Redact(text.ReplaceLineEndings(" ")).Replace('\n', ' ').Trim();

	private static string? Comparable(string? path) => path is not null && IgnoresCase ? path.ToUpperInvariant() : path;

	// The console log appends the help link to the message of an analyzer; the SARIF log does not.
	private static string SplitHelpLink(string message, out Uri? link)
	{
		link = null;
		int start = message.LastIndexOf(" (http", StringComparison.Ordinal);
		if (start < 0 || message[^1] != ')' || !Uri.TryCreate(message[(start + 2)..^1], UriKind.Absolute, out link))
		{
			return message;
		}

		return message[..start];
	}

	// A link that the redactor would change carries a secret, so it is left out as a whole.
	private static Uri? Safe(Uri? link) =>
		link is not null && SecretRedactor.Redact(link.OriginalString) == link.OriginalString ? link : null;

	private static string Cut(string text, int length)
	{
		if (text.Length <= length)
		{
			return text;
		}

		int end = length - ELLIPSIS.Length;
		if (char.IsHighSurrogate(text[end - 1]))
		{
			end--;
		}

		return text[..end] + ELLIPSIS;
	}

	private sealed class Merged(string id, string message, string? file, int? line, int? column)
	{
		public string Id { get; } = id;

		public string Message { get; } = message;

		public string? File { get; } = file;

		public int? Line { get; } = line;

		public int? Column { get; } = column;

		public BuildSeverity Severity { get; set; }

		public string? Project { get; set; }

		public string? FixHint { get; set; }

		public Uri? HelpLink { get; set; }

		public SortedSet<string> TargetFrameworks { get; } = new(StringComparer.Ordinal);
	}
}
