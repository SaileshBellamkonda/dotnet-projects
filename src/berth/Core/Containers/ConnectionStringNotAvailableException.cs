// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Configurations;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when a connection string cannot be resolved.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[PublicAPI]
	public sealed class ConnectionStringNotAvailableException : InvalidOperationException
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ConnectionStringNotAvailableException" /> class.
		/// </summary>
		/// <param name="connectionMode">The connection mode.</param>
		/// <param name="providerType">The provider type.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A null argument keeps failing as it did upstream; a guard would change the exception.")]
		public ConnectionStringNotAvailableException(ConnectionMode connectionMode, Type providerType)
			: base($"The connection string provider '{providerType.FullName}' did not return a connection string for connection mode '{connectionMode}'.")
		{
		}
	}
}
