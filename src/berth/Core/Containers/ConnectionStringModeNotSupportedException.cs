// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers
{
	using System;
	using GoldBull.Berth.Configurations;
	using JetBrains.Annotations;

	/// <summary>
	/// Represents an exception that is thrown when a connection mode is not supported.
	/// </summary>
	[PublicAPI]
	public sealed class ConnectionStringModeNotSupportedException : NotSupportedException
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ConnectionStringModeNotSupportedException" /> class.
		/// </summary>
		/// <param name="connectionMode">The connection mode.</param>
		/// <param name="providerType">The provider type.</param>
		public ConnectionStringModeNotSupportedException(ConnectionMode connectionMode, Type providerType)
			: base($"The connection mode '{connectionMode}' is not supported by connection string provider '{providerType.FullName}'.")
		{
		}
	}
}
