// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.Json;

namespace GoldBull.AgentDotNet.Verification;

/// <summary>
/// Names, writes and reads the files of a concurrency test.
/// </summary>
internal static class ConcurrencyArtifacts
{
	private const int MaxFileNameStem = 80;

	public static string? GetSetting(string? value, string variable)
	{
		string? setting = value ?? Environment.GetEnvironmentVariable(variable);
		return string.IsNullOrWhiteSpace(setting) ? null : setting;
	}

	/// <summary>
	/// Gets the test name of a scenario; a lambda is named after the method that contains it.
	/// </summary>
	public static string GetTestName(MethodInfo scenario)
	{
		// The compiler names a lambda "<Method>b__0" and puts it in a nested "<>c" type of the test class.
		Type? type = scenario.DeclaringType;
		while (type is { DeclaringType: not null } && type.Name.Contains('<', StringComparison.Ordinal))
		{
			type = type.DeclaringType;
		}

		string method = scenario.Name;
		int end = method.IndexOf('>', StringComparison.Ordinal);
		if (method.StartsWith('<') && end > 1)
		{
			method = method[1..end];
		}

		return type is null ? method : $"{type.FullName}.{method}";
	}

	/// <summary>
	/// Reads the trace to replay. A file named by the environment is skipped unless this test and scenario wrote it.
	/// </summary>
	public static async Task<ConcurrencyTrace?> ReadReplayAsync(
		string? requested,
		string testName,
		string scenarioName,
		CancellationToken cancellationToken = default)
	{
		string? path = GetSetting(requested, "AGENTDOTNET_REPLAY_TRACE");
		if (path is null)
		{
			return null;
		}

		path = Path.GetFullPath(path);
		byte[] content = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
		try
		{
			using JsonDocument document = JsonDocument.Parse(content);
			JsonElement root = document.RootElement;
			string? trace = root.GetProperty("trace").GetString();
			bool own = root.GetProperty("testName").GetString() == testName
				&& root.GetProperty("scenario").GetString() == scenarioName;
			if (string.IsNullOrEmpty(trace))
			{
				throw new InvalidDataException($"The file '{path}' holds no trace.");
			}

			return !string.IsNullOrWhiteSpace(requested) || own ? new ConcurrencyTrace(path, trace) : null;
		}
		catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
		{
			throw new InvalidDataException($"The file '{path}' is not a trace file.", exception);
		}
	}

	public static Task<string> WriteTraceAsync(
		string? directory,
		string testName,
		string scenarioName,
		string trace,
		CancellationToken cancellationToken = default)
	{
		return WriteAsync(
			directory ?? Path.Combine(AppContext.BaseDirectory, "coyote-traces"),
			testName,
			".coyote-trace",
			writer =>
			{
				writer.WriteString("testName", testName);
				writer.WriteString("scenario", scenarioName);
				writer.WriteString("trace", trace);
			},
			cancellationToken);
	}

	public static Task<string> WriteReportAsync(
		string directory,
		ConcurrencyTestResult result,
		CancellationToken cancellationToken = default)
	{
		return WriteAsync(
			directory,
			result.TestName,
			".coyote-report.json",
			writer =>
			{
				writer.WriteNumber("version", 1);
				writer.WriteString("testName", result.TestName);
				writer.WriteString("verdict", result.Verdict switch
				{
					ConcurrencyVerdict.Passed => "passed",
					ConcurrencyVerdict.Failed => "failed",
					_ => "incomplete",
				});
				writer.WriteString("tracePath", result.TracePath);
				writer.WriteNumber("iterations", result.Iterations);
				writer.WriteNumber("seed", result.Seed);
				writer.WriteBoolean("replayed", result.Replayed);
				WriteArray(writer, "reasons", result.Reasons);
				WriteArray(writer, "bugs", result.Bugs);
			},
			cancellationToken);
	}

	private static void WriteArray(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
	{
		writer.WriteStartArray(name);
		foreach (string value in values)
		{
			writer.WriteStringValue(value);
		}

		writer.WriteEndArray();
	}

	private static async Task<string> WriteAsync(
		string directory,
		string testName,
		string extension,
		Action<Utf8JsonWriter> writeProperties,
		CancellationToken cancellationToken)
	{
		string stem = string.Concat(testName.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' ? c : '_'));
		if (stem.Length > MaxFileNameStem)
		{
			stem = stem[^MaxFileNameStem..];
		}

		string folder = Path.GetFullPath(directory);
		_ = Directory.CreateDirectory(folder);
		string path = Path.Combine(folder, $"{stem}.{Guid.NewGuid():N}{extension}");

		FileStream stream = File.Create(path);
		await using (stream.ConfigureAwait(false))
		{
			Utf8JsonWriter writer = new(stream);
			await using (writer.ConfigureAwait(false))
			{
				writer.WriteStartObject();
				writeProperties(writer);
				writer.WriteEndObject();
				await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		return path;
	}
}
