// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using JetBrains.Annotations;

	/// <summary>
	/// Represents the connection mode.
	/// </summary>
	[PublicAPI]
	public enum ConnectionMode
	{
		/// <summary>
		/// The connection string for the container.
		/// </summary>
		Container,

		/// <summary>
		/// The connection string for the host.
		/// </summary>
		Host,
	}
}
