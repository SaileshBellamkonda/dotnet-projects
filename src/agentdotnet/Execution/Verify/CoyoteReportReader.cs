// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Reads the JSON reports that concurrency tests write, and builds the commands that replay a failure.
/// </summary>
/// <remarks>
/// A report is written by a test run, so nothing in it is trusted. Only a test name made of known characters, and paths
/// that can be quoted, are put into a command, and only a trace inside the workspace is named.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
public static class CoyoteReportReader
{
	private const string PATTERN = "*.coyote-report.json";
	private const int VERSION = 1;
	private const int MAX_BYTES = 4 * 1024 * 1024;
	private const int MAX_REPORTS = 500;
	private const int MAX_REASONS = 10;
	private const int NAME_LENGTH = 500;
	private const int REASON_LENGTH = 200;
	private const int BUG_LENGTH = 500;

	private const string REPLAY_NOTE =
		"A replay runs one schedule, so a replay without a bug is incomplete and does not show a fix. "
		+ "The raw form needs a .NET SDK that applies -e.";

	/// <summary>
	/// Reads the reports of a folder.
	/// </summary>
	/// <param name="folder">The report folder of one test project run.</param>
	/// <param name="project">The path of the test project.</param>
	/// <param name="root">The full path of the workspace root.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns one result for each report, in file name order. It is empty when the
	/// folder holds no report, which is not a pass. Reports that are not read give one unknown result.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when an argument is blank.</exception>
	public static async Task<IReadOnlyList<CoyoteResult>> ReadFolderAsync(
		string folder,
		string project,
		string root,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folder);
		ArgumentException.ThrowIfNullOrWhiteSpace(project);
		ArgumentException.ThrowIfNullOrWhiteSpace(root);

		string[] files;
		try
		{
			files = Directory.Exists(folder) ? Directory.GetFiles(folder, PATTERN) : [];
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return [Unknown(folder, "The report folder cannot be read.")];
		}

		Array.Sort(files, StringComparer.Ordinal);
		List<CoyoteResult> results = [];
		foreach (string file in files.Take(MAX_REPORTS))
		{
			results.Add(await ReadAsync(file, project, root, cancellationToken).ConfigureAwait(false));
		}

		if (files.Length > MAX_REPORTS)
		{
			results.Add(Unknown(folder, $"{files.Length - MAX_REPORTS} more reports were not read."));
		}

		return results;
	}

	/// <summary>
	/// Reads one report.
	/// </summary>
	/// <param name="reportPath">The report file.</param>
	/// <param name="project">The path of the test project.</param>
	/// <param name="root">The full path of the workspace root.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the result; it is unknown for a report that cannot be read, has another
	/// version or contradicts itself.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when an argument is blank.</exception>
	public static async Task<CoyoteResult> ReadAsync(
		string reportPath,
		string project,
		string root,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reportPath);
		ArgumentException.ThrowIfNullOrWhiteSpace(project);
		ArgumentException.ThrowIfNullOrWhiteSpace(root);

		try
		{
			FileInfo file = new(reportPath);
			if (file.Length > MAX_BYTES)
			{
				return Unknown(reportPath, "The report is too large to read.");
			}

			byte[] content = await File.ReadAllBytesAsync(reportPath, cancellationToken).ConfigureAwait(false);
			using JsonDocument document = JsonDocument.Parse(content);
			return Parse(document.RootElement, reportPath, project, root);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException
			or KeyNotFoundException or InvalidOperationException or FormatException)
		{
			return Unknown(reportPath, "The report cannot be read.");
		}
	}

	private static CoyoteResult Parse(JsonElement report, string reportPath, string project, string root)
	{
		if (report.GetProperty("version").GetInt32() != VERSION)
		{
			return Unknown(reportPath, "The report has an unknown version.");
		}

		string? name = report.GetProperty("testName").GetString();
		string? verdictText = report.GetProperty("verdict").GetString();
		string? trace = report.GetProperty("tracePath").GetString();
		int iterations = report.GetProperty("iterations").GetInt32();
		uint seed = report.GetProperty("seed").GetUInt32();
		bool replayed = report.GetProperty("replayed").GetBoolean();
		List<string> reasons = Texts(report.GetProperty("reasons"), REASON_LENGTH);
		List<string> bugs = Texts(report.GetProperty("bugs"), BUG_LENGTH);

		CoyoteVerdict verdict = verdictText switch
		{
			"failed" => CoyoteVerdict.Failed,
			"incomplete" when bugs.Count == 0 => CoyoteVerdict.Incomplete,
			"passed" when bugs.Count == 0 && reasons.Count == 0 && !replayed && iterations > 0 => CoyoteVerdict.Passed,
			_ => CoyoteVerdict.Unknown,
		};
		if (verdict == CoyoteVerdict.Unknown || string.IsNullOrWhiteSpace(name) || iterations < 0)
		{
			return Unknown(reportPath, "The report has no test name or verdict that agrees with its content.");
		}

		CoyoteResult result = new(verdict, string.Empty)
		{
			Test = Clean(name, NAME_LENGTH),
			ReportPath = reportPath,
			Iterations = iterations,
			Seed = seed,
			Reasons = reasons,
		};

		return verdict switch
		{
			CoyoteVerdict.Passed => result with
			{
				Detail = $"Tested {iterations} schedules with seed {seed} and found no bug. This is not a proof.",
			},
			CoyoteVerdict.Incomplete => result with
			{
				Detail = $"Incomplete after {iterations} schedules ({(reasons.Count == 0 ? "no reason given" : string.Join(", ", reasons))}); this is not a pass.",
			},
			_ => Failed(result, name, trace, bugs.Count == 0 ? "no description" : bugs[0], project, root),
		};
	}

	private static CoyoteResult Failed(CoyoteResult result, string name, string? trace, string bug, string project, string root)
	{
		string found = $"A bug was found: {bug}";
		if (Resolve(trace, root) is not string tracePath)
		{
			return result with { Detail = $"{found} Replay is unavailable: there is no trace file inside the workspace." };
		}

		result = result with { TracePath = tracePath };
		if (name.Length > NAME_LENGTH || !ReplayArguments.IsTestMethod(name))
		{
			return result with { Detail = $"{found} Replay is unavailable: the test name cannot be put into a command." };
		}

		if (ReplayArguments.Quote(project) is not string projectText || ReplayArguments.Quote(tracePath) is not string traceText)
		{
			return result with { Detail = $"{found} Replay is unavailable: a path cannot be put into a command." };
		}

		const string VARIABLE = "AGENTDOTNET_REPLAY_TRACE=";
		string setting = traceText == tracePath ? VARIABLE + tracePath : "\"" + VARIABLE + tracePath + "\"";
		return result with
		{
			Detail = $"{found} {REPLAY_NOTE}",
			Replay = new ReplayCommand(
				$"agentdotnet verify --project {projectText} --test {name} --trace {traceText}",
				$"dotnet test --project {projectText} -e {setting} --filter-method {name}"),
		};
	}

	private static string? Resolve(string? trace, string root)
	{
		if (string.IsNullOrWhiteSpace(trace) || trace.Contains('\0', StringComparison.Ordinal))
		{
			return null;
		}

		try
		{
			return WorkspacePath.TryResolveWithin(root, trace, out string? fullPath) && File.Exists(fullPath) ? fullPath : null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			return null;
		}
	}

	private static List<string> Texts(JsonElement array, int length)
		=> [.. array.EnumerateArray().Take(MAX_REASONS).Select(item => Clean(item.GetString() ?? string.Empty, length))];

	// Text of the code under test: no secrets, no line breaks or terminal control codes, and bounded.
	private static string Clean(string text, int length)
	{
		string line = string.Concat(SecretRedactor.Redact(text).Select(c => char.IsControl(c) ? ' ' : c)).Trim();
		return line.Length <= length ? line : line[..length] + "...";
	}

	private static CoyoteResult Unknown(string reportPath, string detail)
		=> new(CoyoteVerdict.Unknown, detail) { ReportPath = reportPath };
}
