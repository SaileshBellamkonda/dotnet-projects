// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when a connection to the Docker endpoint
	/// cannot be established successfully.
	/// </summary>
	[PublicAPI]
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	public sealed class DockerUnavailableException : Exception
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="DockerUnavailableException" /> class.
		/// </summary>
		/// <param name="message">The message that describes the error.</param>
		public DockerUnavailableException(string message) : base(message)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="DockerUnavailableException" /> class.
		/// </summary>
		/// <param name="message">The message that describes the error.</param>
		/// <param name="innerException">The exception that is the cause of the current exception.</param>
		public DockerUnavailableException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
	}
}
