// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using GoldBull.Berth.Containers;

	using JetBrains.Annotations;

	/// <summary>
	/// A connection string provider.
	/// </summary>
	[PublicAPI]
	public interface IConnectionStringProvider
	{
		/// <summary>
		/// Gets the connection string.
		/// </summary>
		/// <param name="connectionMode">The connection mode.</param>
		/// <returns>The connection string.</returns>
		/// <exception cref="ConnectionStringProviderNotConfiguredException">Thrown when the connection string provider is not configured.</exception>
		[NotNull]
		string GetConnectionString(ConnectionMode connectionMode = ConnectionMode.Host);

		/// <summary>
		/// Gets the connection string.
		/// </summary>
		/// <param name="name">The connection string name.</param>
		/// <param name="connectionMode">The connection mode.</param>
		/// <returns>The connection string.</returns>
		/// <exception cref="ConnectionStringProviderNotConfiguredException">Thrown when the connection string provider is not configured.</exception>
		[NotNull]
		string GetConnectionString(string name, ConnectionMode connectionMode = ConnectionMode.Host);
	}
}
