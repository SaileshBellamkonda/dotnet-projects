// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers
{
	using JetBrains.Annotations;

	/// <summary>
	/// Represents a database container instance that can be accessed with an ADO.NET provider.
	/// </summary>
	[PublicAPI]
	public interface IDatabaseContainer : IContainer
	{
		/// <summary>
		/// Gets the database connection string.
		/// </summary>
		/// <returns>The database connection string.</returns>
		[NotNull]
		string GetConnectionString();
	}
}
