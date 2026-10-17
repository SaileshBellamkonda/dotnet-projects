// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Appends the text a test wants to be read after the run to a file, when the environment names one.
/// </summary>
/// <remarks>
/// A test runner shows the output of a test that passes nowhere, whatever it is told, so the figures a measuring test prints
/// would never reach the log of a run in which it passes. The runner starts the test host with the environment of the shell
/// that started it, so naming a file there is enough: <c>GOLDBULL_TEST_REPORT_FILE=report.txt dotnet test ...</c>. The
/// variable is read on every call, and when it is not set, or is empty, nothing is written and nothing is created. The file is
/// only ever appended to, one writer at a time.
/// </remarks>
internal static class TestReport
{
	/// <summary>The name of the environment variable that holds the path of the report file.</summary>
	public const string FILE_VARIABLE = "GOLDBULL_TEST_REPORT_FILE";

	private static readonly Lock _gate = new();

	/// <summary>Appends <paramref name="text"/> and a line break to the report file, if the environment names one.</summary>
	/// <param name="text">The text to append.</param>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="IOException">The file cannot be written: a report that was asked for and cannot be kept is not hidden.</exception>
	public static void Write(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		string? path = Environment.GetEnvironmentVariable(FILE_VARIABLE);
		if (string.IsNullOrWhiteSpace(path))
		{
			return;
		}

		lock (_gate)
		{
			string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
			if (!string.IsNullOrEmpty(directory))
			{
				_ = Directory.CreateDirectory(directory);
			}

			File.AppendAllText(path, text + Environment.NewLine);
		}
	}
}
