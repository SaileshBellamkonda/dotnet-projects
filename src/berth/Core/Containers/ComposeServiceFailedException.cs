// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Globalization;
	using System.Linq;
	using System.Text;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when one or more Docker Compose
	/// services did not start successfully.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[PublicAPI]
	public sealed class ComposeServiceFailedException : Exception
	{
		private static readonly string[] LineEndings = { "\r\n", "\n" };

		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeServiceFailedException" /> class.
		/// </summary>
		/// <param name="projectName">The Docker Compose project name.</param>
		/// <param name="failures">The exception of each Docker Compose service that failed, indexed by its display name.</param>
		public ComposeServiceFailedException(string projectName, IEnumerable<KeyValuePair<string, Exception>> failures)
			: this(projectName, failures.ToArray())
		{
		}

		private ComposeServiceFailedException(string projectName, IReadOnlyCollection<KeyValuePair<string, Exception>> failures)
			: base(CreateMessage(projectName, failures), new AggregateException(failures.Select(failure => failure.Value)))
		{
		}

		private static string CreateMessage(string projectName, IReadOnlyCollection<KeyValuePair<string, Exception>> failures)
		{
			var serviceNames = failures.Select(failure => failure.Key);

			var exceptionInfo = new StringBuilder(256);
			exceptionInfo.Append(CultureInfo.CurrentCulture, $"The Docker Compose service(s) '{string.Join("', '", serviceNames)}' in the project '{projectName}' did not start successfully.");

			foreach (var failure in failures)
			{
				var failureLines = failure.Value.Message
					.Split(LineEndings, StringSplitOptions.RemoveEmptyEntries)
					.Select(line => "    " + line);

				exceptionInfo.AppendLine();
				exceptionInfo.AppendLine(CultureInfo.CurrentCulture, $"  {failure.Key}: ");
				exceptionInfo.Append(string.Join(Environment.NewLine, failureLines));
			}

			return exceptionInfo.ToString();
		}
	}
}
