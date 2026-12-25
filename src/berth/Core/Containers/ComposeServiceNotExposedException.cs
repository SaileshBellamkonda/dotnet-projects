// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when a Docker Compose service port is
	/// not exposed.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[PublicAPI]
	public sealed class ComposeServiceNotExposedException : InvalidOperationException
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeServiceNotExposedException" /> class.
		/// </summary>
		/// <param name="serviceName">The Docker Compose service name.</param>
		/// <param name="servicePort">The Docker Compose service port.</param>
		public ComposeServiceNotExposedException(string serviceName, ushort servicePort)
			: base($"The port {servicePort} of the Docker Compose service '{serviceName}' is not exposed. Expose the service port using the builder method WithExposedService(string, ushort).")
		{
		}
	}
}
