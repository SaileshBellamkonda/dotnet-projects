// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Reads the console output of the <c>apicompat</c> tool.
/// </summary>
/// <remarks>
/// The tool ends with the exit code 1 both for a breaking change and for its own failure, so the outcome comes from what
/// it printed. Without a difference and without its line of success, nothing is known to have been compared.
/// </remarks>
internal static partial class ApiCompatOutput
{
	private const string SUCCESS = "without finding any breaking changes";

	public static (CheckOutcome Outcome, IReadOnlyList<string> Breaks) Read(int exitCode, string output, string baseline, string current)
	{
		string[] breaks =
		[
			.. Difference().Matches(output)
				.Select(match => SecretRedactor.Redact(Shorten(match.Groups[1].Value.TrimEnd(), baseline, current)))
				.Distinct(StringComparer.Ordinal),
		];
		if (breaks.Length > 0)
		{
			return (CheckOutcome.Findings, breaks);
		}

		return exitCode == 0 && output.Contains(SUCCESS, StringComparison.Ordinal)
			? (CheckOutcome.Clean, breaks)
			: (CheckOutcome.NotRun, breaks);
	}

	// The paths of the two assemblies are long and say nothing beyond the side.
	private static string Shorten(string message, string baseline, string current)
		=> message.Replace(baseline, "baseline", StringComparison.Ordinal).Replace(current, "current", StringComparison.Ordinal);

	[GeneratedRegex(@"^(CP\d{4}: .*)$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
	private static partial Regex Difference();
}
