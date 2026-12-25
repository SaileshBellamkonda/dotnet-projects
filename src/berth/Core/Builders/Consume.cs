// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using System.Diagnostics.CodeAnalysis;
	using System.IO;

	using GoldBull.Berth.Configurations;

	using JetBrains.Annotations;

	/// <summary>
	/// Collection of pre-configured output consumers.
	/// </summary>
	[PublicAPI]
	public static class Consume
	{
		/// <summary>
		/// Does not consume the output of the Testcontainer.
		/// </summary>
		/// <returns>A output consumer.</returns>
		[PublicAPI]
		public static IOutputConsumer DoNotConsumeStdoutAndStderr()
		{
			return RedirectStdoutAndStderrToNull.Instance;
		}

		/// <summary>
		/// Redirects the output of the Testcontainer to <see cref="System.Console" />.
		/// </summary>
		/// <returns>A output consumer.</returns>
		[PublicAPI]
		public static IOutputConsumer RedirectStdoutAndStderrToConsole()
		{
			return new RedirectStdoutAndStderrToStream();
		}

		/// <summary>
		/// Redirects the output of the Testcontainer to the given streams.
		/// </summary>
		/// <remarks>
		/// The output consumer takes ownership of the streams and closes them when
		/// it is disposed. Dispose it only after the containers that write to it
		/// have stopped, otherwise their remaining output is lost.
		/// </remarks>
		/// <param name="stdout">Receives Stdout.</param>
		/// <param name="stderr">Receives Stderr.</param>
		/// <returns>A output consumer.</returns>
		[PublicAPI]
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A null argument keeps failing as it did upstream; a guard would change the exception.")]
		public static IOutputConsumer RedirectStdoutAndStderrToStream(Stream stdout, Stream stderr)
		{
			return new RedirectStdoutAndStderrToStream(stdout, stderr);
		}
	}
}
