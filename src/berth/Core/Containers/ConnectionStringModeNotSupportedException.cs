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
	/// Represents an exception that is thrown when a connection mode is not supported.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[PublicAPI]
	public sealed class ConnectionStringModeNotSupportedException : NotSupportedException
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ConnectionStringModeNotSupportedException" /> class.
		/// </summary>
		/// <param name="connectionMode">The connection mode.</param>
		/// <param name="providerType">The provider type.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A null argument keeps failing as it did upstream; a guard would change the exception.")]
		public ConnectionStringModeNotSupportedException(ConnectionMode connectionMode, Type providerType)
			: base($"The connection mode '{connectionMode}' is not supported by connection string provider '{providerType.FullName}'.")
		{
		}
	}
}
