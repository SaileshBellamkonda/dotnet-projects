// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// The environment variables and the files of the throughput test: which launch this is, where its files go, and how launches are written and read back.
/// </summary>
internal static class PerfFiles
{
	/// <summary>The environment variable that names the directory of the launch files and of the report.</summary>
	internal const string REPORT_DIRECTORY_VARIABLE = "TEXTEXTRACT_PERF_REPORT_DIR";

	/// <summary>The environment variable that holds the one-based index of the launch.</summary>
	internal const string LAUNCH_VARIABLE = "TEXTEXTRACT_PERF_LAUNCH";

	/// <summary>The environment variable that names the commit that was built.</summary>
	internal const string COMMIT_VARIABLE = "TEXTEXTRACT_PERF_COMMIT";

	/// <summary>The environment variable that selects how the extraction benchmark is fed: <c>string</c> (the default) or <c>reader</c>.</summary>
	internal const string INPUT_VARIABLE = "TEXTEXTRACT_PERF_INPUT";

	/// <summary>The name of the Markdown report.</summary>
	internal const string REPORT_FILE = "engine-perf-report.md";

	/// <summary>The name of the table of the extraction benchmark.</summary>
	internal const string FIXTURES_FILE = "engine-perf-fixtures.csv";

	/// <summary>The name of the table of the reading benchmark.</summary>
	internal const string TEMPLATES_FILE = "engine-perf-templates.csv";

	/// <summary>The commit that a launch records when its variable is not set. The report warns about every launch that has it.</summary>
	internal const string UNKNOWN_COMMIT = "unknown";

	private const string DEFAULT_DIRECTORY = "perf-report";
	private const string LAUNCH_PREFIX = "launch-";
	private const string LAUNCH_EXTENSION = ".json";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

	private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

	/// <summary>Reads the launch index from the text of its variable.</summary>
	/// <param name="value">The text, or <see langword="null"/> when the variable is not set.</param>
	/// <returns>The index; one when the variable is not set.</returns>
	/// <exception cref="InvalidOperationException">The text is not a positive whole number.</exception>
	internal static int ParseLaunch(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return 1;
		}

		if (!int.TryParse(value, NumberStyles.None | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int launch) || launch < 1)
		{
			throw new InvalidOperationException("The environment variable " + LAUNCH_VARIABLE + " must be a positive whole number, but it is '" + value + "'.");
		}

		return launch;
	}

	/// <summary>Reads the commit from the text of its variable.</summary>
	/// <param name="value">The text, or <see langword="null"/> when the variable is not set.</param>
	/// <returns>The commit without blanks around it, or <c>unknown</c>.</returns>
	internal static string ParseCommit(string? value)
	{
		return string.IsNullOrWhiteSpace(value) ? UNKNOWN_COMMIT : value.Trim();
	}

	/// <summary>Reads the input form of the extraction benchmark from the text of its variable.</summary>
	/// <param name="value">The text, or <see langword="null"/> when the variable is not set.</param>
	/// <returns><see langword="true"/> when every extraction reads a <see cref="TextReader"/>; <see langword="false"/> when it is handed the string, which is also the case when the variable is not set.</returns>
	/// <exception cref="InvalidOperationException">The text is neither <c>string</c> nor <c>reader</c>.</exception>
	internal static bool ParseReaderInput(string? value)
	{
		return value?.Trim() switch
		{
			null or "" or "string" => false,
			"reader" => true,
			_ => throw new InvalidOperationException("The environment variable " + INPUT_VARIABLE + " must be 'string' or 'reader', but it is '" + value + "'."),
		};
	}

	/// <summary>Gets the directory of the files from the text of its variable.</summary>
	/// <param name="value">The text, or <see langword="null"/> when the variable is not set.</param>
	/// <returns>The directory; a folder next to the test assembly when the variable is not set.</returns>
	internal static string ResolveReportDirectory(string? value)
	{
		return string.IsNullOrWhiteSpace(value) ? Path.Combine(AppContext.BaseDirectory, DEFAULT_DIRECTORY) : value;
	}

	/// <summary>Writes the file of one launch.</summary>
	/// <param name="directory">The directory; created when it does not exist.</param>
	/// <param name="launch">The launch.</param>
	/// <returns>The path of the file.</returns>
	internal static string WriteLaunch(string directory, PerfLaunch launch)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		ArgumentNullException.ThrowIfNull(launch);

		_ = Directory.CreateDirectory(directory);
		string path = Path.Combine(directory, LAUNCH_PREFIX + launch.Launch.ToString(CultureInfo.InvariantCulture) + LAUNCH_EXTENSION);
		File.WriteAllText(path, JsonSerializer.Serialize(launch, _json), _utf8);
		return path;
	}

	/// <summary>Reads the files of all launches in a directory.</summary>
	/// <param name="directory">The directory.</param>
	/// <returns>The launches in the order of their index.</returns>
	/// <exception cref="InvalidDataException">A file does not hold a launch, or two files hold the same launch.</exception>
	internal static IReadOnlyList<PerfLaunch> ReadLaunches(string directory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		List<PerfLaunch> launches = [];
		foreach (string path in Directory.EnumerateFiles(directory, LAUNCH_PREFIX + "*" + LAUNCH_EXTENSION))
		{
			PerfLaunch? launch = JsonSerializer.Deserialize<PerfLaunch>(File.ReadAllText(path, _utf8), _json);
			if (launch is null)
			{
				throw new InvalidDataException("The file '" + Path.GetFileName(path) + "' does not hold a launch.");
			}

			if (launches.Exists(existing => existing.Launch == launch.Launch))
			{
				throw new InvalidDataException("The file '" + Path.GetFileName(path) + "' holds launch " + launch.Launch.ToString(CultureInfo.InvariantCulture) + ", which another file holds too.");
			}

			launches.Add(launch);
		}

		launches.Sort(static (left, right) => left.Launch.CompareTo(right.Launch));
		return launches;
	}

	/// <summary>Writes the report and the two tables of a summary.</summary>
	/// <param name="directory">The directory; created when it does not exist.</param>
	/// <param name="summary">The summary.</param>
	/// <returns>The text of the Markdown report.</returns>
	internal static string WriteReport(string directory, PerfSummary summary)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		ArgumentNullException.ThrowIfNull(summary);

		_ = Directory.CreateDirectory(directory);
		string text = PerfReport.FormatMarkdown(summary);
		File.WriteAllText(Path.Combine(directory, REPORT_FILE), text, _utf8);
		File.WriteAllText(Path.Combine(directory, FIXTURES_FILE), PerfReport.FormatFixturesCsv(summary), _utf8);
		File.WriteAllText(Path.Combine(directory, TEMPLATES_FILE), PerfReport.FormatTemplatesCsv(summary), _utf8);
		return text;
	}
}
