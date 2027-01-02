// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Reads the JSON report of Stryker.NET, in the schema of the mutation testing elements.
/// </summary>
internal static class StrykerReportReader
{
	private const int MAX_REPLACEMENT = 80;

	/// <summary>
	/// Reads a report.
	/// </summary>
	/// <returns>The number of tested mutants, the survivors in file and line order, and whether a mutant that should have run did not, such as one left pending or one whose test run crashed.</returns>
	/// <exception cref="JsonException">Thrown when the text is not such a report.</exception>
	public static (int Tested, IReadOnlyList<string> Survivors, bool Incomplete) Read(ReadOnlyMemory<byte> report, string workspaceRoot)
	{
		using JsonDocument document = JsonDocument.Parse(report);
		try
		{
			JsonElement root = document.RootElement;
			string projectRoot = root.TryGetProperty("projectRoot", out JsonElement folder) ? folder.GetString() ?? workspaceRoot : workspaceRoot;
			int tested = 0;
			bool incomplete = false;
			List<(string File, int Line, string Text)> survivors = [];
			foreach (JsonProperty file in root.GetProperty("files").EnumerateObject())
			{
				string path = Path.GetRelativePath(workspaceRoot, Path.GetFullPath(file.Name, projectRoot)).Replace('\\', '/');
				foreach (JsonElement mutant in file.Value.GetProperty("mutants").EnumerateArray())
				{
					string? status = mutant.GetProperty("status").GetString();
					// An ignored or uncompilable mutant was never to run; any other status leaves the result open.
					incomplete |= status is not ("Killed" or "Timeout" or "Survived" or "NoCoverage" or "Ignored" or "CompileError");
					if (status is not ("Killed" or "Timeout" or "Survived" or "NoCoverage"))
					{
						continue;
					}

					tested++;
					if (status is "Survived" or "NoCoverage")
					{
						int line = mutant.GetProperty("location").GetProperty("start").GetProperty("line").GetInt32();
						survivors.Add((path, line, Describe(path, line, mutant, status)));
					}
				}
			}

			return (
				tested,
				[.. survivors.OrderBy(static s => s.File, StringComparer.Ordinal).ThenBy(static s => s.Line).Select(static s => s.Text)],
				incomplete);
		}
		catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
		{
			throw new JsonException("The text is not a mutation testing report.", exception);
		}
	}

	private static string Describe(string path, int line, JsonElement mutant, string status)
	{
		string mutator = mutant.GetProperty("mutatorName").GetString() ?? "mutant";
		string replacement = mutant.TryGetProperty("replacement", out JsonElement value) ? value.GetString() ?? string.Empty : string.Empty;
		replacement = string.Join(' ', replacement.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
		if (replacement.Length > MAX_REPLACEMENT)
		{
			replacement = replacement[..MAX_REPLACEMENT] + "...";
		}

		string uncovered = status == "NoCoverage" ? " (no test runs it)" : string.Empty;
		return SecretRedactor.Redact(string.Create(CultureInfo.InvariantCulture, $"{path}:{line} {mutator}: {replacement}{uncovered}"));
	}
}
