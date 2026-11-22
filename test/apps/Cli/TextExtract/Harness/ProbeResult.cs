// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>What a run of the converter application produced: the exit code and the bytes of both output streams.</summary>
internal sealed class ProbeResult
{
	private const int DESCRIPTION_LIMIT = 4000;

	/// <summary>Creates a result.</summary>
	/// <param name="exitCode">The exit code of the process.</param>
	/// <param name="standardOutputBytes">The bytes written to standard output.</param>
	/// <param name="standardErrorBytes">The bytes written to standard error.</param>
	internal ProbeResult(int exitCode, byte[] standardOutputBytes, byte[] standardErrorBytes)
	{
		ExitCode = exitCode;
		StandardOutputBytes = standardOutputBytes;
		StandardErrorBytes = standardErrorBytes;
	}

	/// <summary>Gets the exit code of the process.</summary>
	internal int ExitCode { get; }

	/// <summary>Gets the bytes written to standard output.</summary>
	internal byte[] StandardOutputBytes { get; }

	/// <summary>Gets the bytes written to standard error.</summary>
	internal byte[] StandardErrorBytes { get; }

	/// <summary>Gets standard output as text; invalid UTF-8 and a byte-order mark kept as written (the decoder is strict).</summary>
	internal string StandardOutput => Texts.StrictUtf8(StandardOutputBytes);

	/// <summary>Gets standard error as text (strict UTF-8).</summary>
	internal string StandardError => Texts.StrictUtf8(StandardErrorBytes);

	/// <summary>Gets the lines of standard output, split at LF only (a final LF does not start another line; a CR stays in its line).</summary>
	internal IReadOnlyList<string> ReportLines => Texts.SplitLines(StandardOutput);

	/// <summary>Gets the lines of standard error, split at LF only.</summary>
	internal IReadOnlyList<string> ErrorLines => Texts.SplitLines(StandardError);

	/// <summary>Fails the test, with both output streams in the message, unless the process ended with the given exit code.</summary>
	/// <param name="expected">The expected exit code.</param>
	internal void AssertExitCode(int expected)
	{
		if (ExitCode != expected)
		{
			Assert.Fail($"Expected exit code {expected} but the converter ended with {ExitCode}.{Environment.NewLine}{Describe()}");
		}
	}

	/// <summary>Describes both output streams for the message of a failed assertion.</summary>
	/// <returns>The text of standard output and standard error, each cut to a few thousand characters.</returns>
	internal string Describe()
	{
		return "standard output:" + Environment.NewLine + Cut(Encoding.UTF8.GetString(StandardOutputBytes))
			+ Environment.NewLine + "standard error:" + Environment.NewLine + Cut(Encoding.UTF8.GetString(StandardErrorBytes));
	}

	private static string Cut(string text)
	{
		return text.Length <= DESCRIPTION_LIMIT ? text : text[..DESCRIPTION_LIMIT] + "...";
	}
}
