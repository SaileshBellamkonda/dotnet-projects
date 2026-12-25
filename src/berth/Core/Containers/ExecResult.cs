// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System.Diagnostics.CodeAnalysis;

	using JetBrains.Annotations;

	/// <summary>
	/// A command exec result.
	/// </summary>
	[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "The result is only read; equality would add public API.")]
	[PublicAPI]
	public readonly struct ExecResult
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ExecResult" /> struct.
		/// </summary>
		/// <param name="stdout">The stdout output.</param>
		/// <param name="stderr">The stderr output.</param>
		/// <param name="exitCode">The exit code.</param>
		public ExecResult(string stdout, string stderr, long? exitCode)
		{
			Stdout = stdout;
			Stderr = stderr;
			ExitCode = exitCode;
		}

		/// <summary>
		/// Gets the stdout output.
		/// </summary>
		[PublicAPI]
		public string Stdout { get; }

		/// <summary>
		/// Gets the stderr output.
		/// </summary>
		[PublicAPI]
		public string Stderr { get; }

		/// <summary>
		/// Gets the exit code.
		/// </summary>
		[PublicAPI]
		public long? ExitCode { get; }
	}
}
