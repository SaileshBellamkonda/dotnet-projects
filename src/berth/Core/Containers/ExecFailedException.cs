// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers;

/// <summary>
/// Represents an exception that is thrown when executing a command inside a
/// running container fails.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="ExecFailedException" /> class.
/// </remarks>
/// <param name="execResult">The result of the failed command.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
[PublicAPI]
public sealed class ExecFailedException(ExecResult execResult) : Exception(CreateMessage(execResult))
{
	private static readonly string[] _lineEndings = ["\r\n", "\n"];

	/// <summary>
	/// Gets the result of the failed command.
	/// </summary>
	public ExecResult ExecResult { get; } = execResult;

	private static string CreateMessage(ExecResult execResult)
	{
		var exceptionInfo = new StringBuilder(256);
		exceptionInfo.Append(CultureInfo.CurrentCulture, $"Process exited with code {execResult.ExitCode}.");

		if (!string.IsNullOrEmpty(execResult.Stdout))
		{
			IEnumerable<string> stdoutLines = execResult.Stdout
				.Split(_lineEndings, StringSplitOptions.RemoveEmptyEntries)
				.Select(line => "    " + line);

			exceptionInfo.AppendLine();
			exceptionInfo.AppendLine("  Stdout: ");
			exceptionInfo.AppendJoin(Environment.NewLine, stdoutLines);
		}

		if (!string.IsNullOrEmpty(execResult.Stderr))
		{
			IEnumerable<string> stderrLines = execResult.Stderr
				.Split(_lineEndings, StringSplitOptions.RemoveEmptyEntries)
				.Select(line => "    " + line);

			exceptionInfo.AppendLine();
			exceptionInfo.AppendLine("  Stderr: ");
			exceptionInfo.AppendJoin(Environment.NewLine, stderrLines);
		}

		return exceptionInfo.ToString();
	}
}
