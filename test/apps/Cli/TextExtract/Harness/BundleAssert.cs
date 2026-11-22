// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>Assertions about the files a run left in the output directory and about the way a usage error is reported.</summary>
internal static class BundleAssert
{
	/// <summary>
	/// Fails unless the snapshot holds exactly the given files and directories (no other entry) and each has exactly the bytes of
	/// the given text encoded as UTF-8 without byte-order mark.
	/// </summary>
	/// <param name="snapshot">The snapshot of the output directory.</param>
	/// <param name="expected">The expected files: name and text.</param>
	/// <param name="directories">The expected sub-directories (empty when none).</param>
	internal static void Files(TreeSnapshot snapshot, IReadOnlyDictionary<string, string> expected, IReadOnlyCollection<string>? directories = null)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(expected);
		Assert.True(snapshot.Exists, "The output directory does not exist.");
		Assert.Equal(expected.Keys.Concat(directories ?? []).Order(StringComparer.Ordinal).ToArray(), snapshot.Paths.ToArray());
		foreach (KeyValuePair<string, string> file in expected)
		{
			Assert.Equal(file.Value, snapshot.TextOf(file.Key));
			Assert.Equal(Texts.Utf8().GetBytes(file.Value), snapshot.BytesOf(file.Key));
		}
	}

	/// <summary>
	/// Fails unless the run ended as a usage error: exit code 2, one line on standard error and no summary line of a conversion on
	/// standard output.
	/// </summary>
	/// <param name="result">The result of the run.</param>
	internal static void UsageError(ProbeResult result)
	{
		ArgumentNullException.ThrowIfNull(result);
		result.AssertExitCode(2);

		string error = result.StandardError;
		string line = error.EndsWith("\r\n", StringComparison.Ordinal)
			? error[..^2]
			: error.EndsWith('\n') ? error[..^1] : error;
		Assert.False(string.IsNullOrWhiteSpace(line), "A usage error must put one line on standard error; there is none.");
		Assert.False(line.Contains('\n', StringComparison.Ordinal) || line.Contains('\r', StringComparison.Ordinal), $"A usage error must put exactly one line on standard error:{Environment.NewLine}{error}");
		Assert.DoesNotContain(result.ReportLines, static reported => reported.StartsWith("converted ", StringComparison.Ordinal));
	}
}
