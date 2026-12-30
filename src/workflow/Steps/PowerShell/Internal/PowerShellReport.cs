// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>What the wrapper reported about a run.</summary>
/// <param name="Status"><c>ok</c> when the script ran, else what stopped it: <c>version</c>, <c>hostkey</c>, <c>auth</c>, <c>connect</c> or <c>remote</c>.</param>
/// <param name="ExitCode">The exit code of the script.</param>
/// <param name="OutputCut">Whether the output was cut.</param>
/// <param name="ErrorsCut">Whether the errors were cut.</param>
/// <param name="Failed">Whether the script had an error.</param>
/// <param name="Output">The output, secrets still in it.</param>
/// <param name="Errors">The errors, secrets still in them.</param>
internal sealed record PowerShellReport(string Status, int ExitCode, bool OutputCut, bool ErrorsCut, bool Failed, string Output, string Errors)
{
	/// <summary>Reads the last report line of a run.</summary>
	/// <param name="marker">The marker of the run.</param>
	/// <param name="standardOutput">What the program wrote.</param>
	/// <returns>The report, or <see langword="null"/> when there is none that is whole.</returns>
	public static PowerShellReport? Parse(string marker, string standardOutput)
	{
		int start = standardOutput.LastIndexOf(marker + "|", StringComparison.Ordinal);
		if (start < 0)
		{
			return null;
		}

		int end = standardOutput.IndexOf('\n', start);
		string[] parts = (end < 0 ? standardOutput[start..] : standardOutput[start..end]).TrimEnd('\r').Split('|');
		if (parts.Length != 9 || parts[8] != "end" || !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int exitCode))
		{
			return null;
		}

		try
		{
			return new PowerShellReport(
				parts[1], exitCode, parts[3] == "1", parts[4] == "1", parts[5] == "1",
				Encoding.UTF8.GetString(Convert.FromBase64String(parts[6])),
				Encoding.UTF8.GetString(Convert.FromBase64String(parts[7])));
		}
		catch (FormatException)
		{
			return null;
		}
	}

	// The texts can hold secrets
	public override string ToString() => Status;
}
