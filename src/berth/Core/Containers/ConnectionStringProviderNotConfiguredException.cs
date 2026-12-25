// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when the connection string provider is not configured.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[PublicAPI]
	public sealed class ConnectionStringProviderNotConfiguredException : Exception
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ConnectionStringProviderNotConfiguredException" /> class.
		/// </summary>
		public ConnectionStringProviderNotConfiguredException()
			: base("No connection string provider is configured for this container.")
		{
		}
	}
}
