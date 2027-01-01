// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.RegularExpressions;

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Reads the errors and warnings of the console output of a restore or a build, in English.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
public static partial class BuildLogReader
{
	/// <summary>The id of a diagnostic whose line names no code.</summary>
	public const string NO_CODE = "NOCODE";

	private const int DETAIL_LINES = 20;
	private const int DETAIL_LINE_LENGTH = 500;
	private const int TIMEOUT_MILLISECONDS = 1000;

	/// <summary>
	/// Reads the output of one restore or build.
	/// </summary>
	/// <param name="lines">The lines of the output.</param>
	/// <param name="exitCode">The exit code of the command.</param>
	/// <returns>
	/// The distinct diagnostics in the order of the output. The status is <see cref="CheckOutcome.Unknown"/>, with the last
	/// lines as detail, when the command failed without an error that can be read, or when a line took too long to read.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="lines"/> is <see langword="null"/>.</exception>
	public static CheckResult Read(IEnumerable<string> lines, int exitCode)
	{
		ArgumentNullException.ThrowIfNull(lines);

		List<BuildDiagnostic> diagnostics = [];
		HashSet<BuildDiagnostic> seen = [];
		Queue<string> tail = new(DETAIL_LINES);
		bool hasError = false;
		bool timedOut = false;
		foreach (string line in lines)
		{
			if (string.IsNullOrWhiteSpace(line))
			{
				continue;
			}

			if (tail.Count == DETAIL_LINES)
			{
				tail.Dequeue();
			}

			tail.Enqueue(line);

			try
			{
				if (Parse(line.TrimEnd()) is BuildDiagnostic diagnostic && seen.Add(diagnostic))
				{
					diagnostics.Add(diagnostic);
					hasError |= diagnostic.Severity == BuildSeverity.Error;
				}
			}
			catch (RegexMatchTimeoutException)
			{
				timedOut = true;
			}
		}

		string? reason = (exitCode != 0 && !hasError, timedOut) switch
		{
			(true, _) => string.Create(CultureInfo.InvariantCulture, $"The command failed with exit code {exitCode} and its output holds no error that can be read."),
			(false, true) => "A line of the output took too long to read.",
			_ => null,
		};

		return new CheckResult
		{
			Status = reason is null ? CheckOutcome.Clean : CheckOutcome.Unknown,
			Diagnostics = diagnostics,
			Detail = reason is null ? null : string.Join('\n', [reason, .. CutRedacted(tail)]),
		};
	}

	// Redacted before it is cut, so that a cut cannot split a secret from what marks it; all lines at once, for a key block.
	private static IEnumerable<string> CutRedacted(IEnumerable<string> lines)
		=> SecretRedactor.Redact(string.Join('\n', lines))
			.Split('\n')
			.Select(static line => line.Length > DETAIL_LINE_LENGTH ? line[..DETAIL_LINE_LENGTH] : line);

	private static BuildDiagnostic? Parse(string line)
	{
		// Most lines of a log name neither, so they never reach the expression.
		if (!line.Contains("error", StringComparison.Ordinal) && !line.Contains("warning", StringComparison.Ordinal))
		{
			return null;
		}

		Match match = DiagnosticLine().Match(line);
		string origin = match.Groups["origin"].Value;
		string code = match.Groups["code"].Value;

		// Without an origin, only a code with a digit tells a diagnostic from ordinary text such as "error handling:".
		if (!match.Success || (origin.Length == 0 && !code.Any(char.IsAsciiDigit)))
		{
			return null;
		}

		Match location = Location().Match(origin);
		string source = location.Success ? location.Groups["file"].Value : origin;
		bool isFile = location.Success || IsFile(source);
		string project = match.Groups["project"].Value;
		if (!IsProject(project))
		{
			project = IsProject(source) ? source : "";
		}

		return new BuildDiagnostic
		{
			Id = code.Length == 0 ? NO_CODE : code,
			Severity = match.Groups["category"].Value == "error" ? BuildSeverity.Error : BuildSeverity.Warning,
			Message = match.Groups["message"].Value,
			File = isFile ? source : null,
			Line = ReadNumber(location.Groups["line"]),
			Column = ReadNumber(location.Groups["column"]),
			Origin = isFile || source.Length == 0 ? null : source,
			Project = project.Length == 0 ? null : project,
			TargetFramework = ReadTargetFramework(match.Groups["properties"].Value),
		};
	}

	private static bool IsFile(string origin) =>
		origin.AsSpan().ContainsAny('/', '\\')
		|| IsProject(origin)
		|| origin.EndsWith(".targets", StringComparison.OrdinalIgnoreCase)
		|| origin.EndsWith(".props", StringComparison.OrdinalIgnoreCase)
		|| origin.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

	private static bool IsProject(string path) => path.EndsWith("proj", StringComparison.OrdinalIgnoreCase);

	private static int? ReadNumber(Group group) =>
		int.TryParse(group.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : null;

	private static string? ReadTargetFramework(string properties)
	{
		const string NAME = "TargetFramework=";
		foreach (string property in properties.Split([";", "::"], StringSplitOptions.RemoveEmptyEntries))
		{
			if (property.StartsWith(NAME, StringComparison.OrdinalIgnoreCase))
			{
				return property[NAME.Length..];
			}
		}

		return null;
	}

	[GeneratedRegex(
		@"^\s*(?:\d+(?::\d+)?>)?(?:(?<origin>\S.*?)\s*:\s+)?(?:fatal\s+)?(?<category>error|warning)(?:\s+(?<code>[^\s:]+))?\s*:(?:\s+(?<message>.*?))?(?:\s\[(?<project>[^\[\]]+?(?:proj|\.slnx?|\.slnf))(?:::(?<properties>[^\[\]]*))?\])?$",
		RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
		TIMEOUT_MILLISECONDS)]
	private static partial Regex DiagnosticLine();

	[GeneratedRegex(
		@"^(?<file>.*?)\((?<line>\d+)(?:-\d+)?(?:,(?<column>\d+)(?:-\d+)?(?:,\d+,\d+)?)?\)$",
		RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
		TIMEOUT_MILLISECONDS)]
	private static partial Regex Location();
}
