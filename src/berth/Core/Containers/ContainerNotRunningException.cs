// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers;

/// <summary>
/// Represents an exception that is thrown when a container is not running anymore,
/// and exited unexpectedly.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="ContainerNotRunningException" /> class.
/// </remarks>
/// <param name="id">The container id.</param>
/// <param name="stdout">The stdout.</param>
/// <param name="stderr">The stderr.</param>
/// <param name="exitCode">The exit code.</param>
/// <param name="exception">The inner exception.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
[PublicAPI]
public sealed class ContainerNotRunningException(string id, string stdout, string stderr, long exitCode, [CanBeNull] Exception? exception) : Exception(CreateMessage(id, stdout, stderr, exitCode), exception)
{
	private static readonly string[] _lineEndings = ["\r\n", "\n"];

	private static string CreateMessage(string id, string stdout, string stderr, long exitCode)
	{
		var exceptionInfo = new StringBuilder(256);
		exceptionInfo.Append(CultureInfo.CurrentCulture, $"Container {id} exited with code {exitCode}.");

		if (!string.IsNullOrEmpty(stdout))
		{
			IEnumerable<string> stdoutLines = stdout
				.Split(_lineEndings, StringSplitOptions.RemoveEmptyEntries)
				.Select(line => "    " + line);

			exceptionInfo.AppendLine();
			exceptionInfo.AppendLine("  Stdout: ");
			exceptionInfo.AppendJoin(Environment.NewLine, stdoutLines);
		}

		if (!string.IsNullOrEmpty(stderr))
		{
			IEnumerable<string> stderrLines = stderr
				.Split(_lineEndings, StringSplitOptions.RemoveEmptyEntries)
				.Select(line => "    " + line);

			exceptionInfo.AppendLine();
			exceptionInfo.AppendLine("  Stderr: ");
			exceptionInfo.AppendJoin(Environment.NewLine, stderrLines);
		}

		return exceptionInfo.ToString();
	}
}
