// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.Globalization;
	using System.Linq;
	using System.Text;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when executing a command inside a
	/// running container fails.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[PublicAPI]
	public sealed class ExecFailedException : Exception
	{
		private static readonly string[] LineEndings = { "\r\n", "\n" };

		/// <summary>
		/// Initializes a new instance of the <see cref="ExecFailedException" /> class.
		/// </summary>
		/// <param name="execResult">The result of the failed command.</param>
		public ExecFailedException(ExecResult execResult)
			: base(CreateMessage(execResult))
		{
			ExecResult = execResult;
		}

		/// <summary>
		/// Gets the result of the failed command.
		/// </summary>
		public ExecResult ExecResult { get; }

		private static string CreateMessage(ExecResult execResult)
		{
			var exceptionInfo = new StringBuilder(256);
			exceptionInfo.Append(CultureInfo.CurrentCulture, $"Process exited with code {execResult.ExitCode}.");

			if (!string.IsNullOrEmpty(execResult.Stdout))
			{
				var stdoutLines = execResult.Stdout
					.Split(LineEndings, StringSplitOptions.RemoveEmptyEntries)
					.Select(line => "    " + line);

				exceptionInfo.AppendLine();
				exceptionInfo.AppendLine("  Stdout: ");
				exceptionInfo.Append(string.Join(Environment.NewLine, stdoutLines));
			}

			if (!string.IsNullOrEmpty(execResult.Stderr))
			{
				var stderrLines = execResult.Stderr
					.Split(LineEndings, StringSplitOptions.RemoveEmptyEntries)
					.Select(line => "    " + line);

				exceptionInfo.AppendLine();
				exceptionInfo.AppendLine("  Stderr: ");
				exceptionInfo.Append(string.Join(Environment.NewLine, stderrLines));
			}

			return exceptionInfo.ToString();
		}
	}
}
