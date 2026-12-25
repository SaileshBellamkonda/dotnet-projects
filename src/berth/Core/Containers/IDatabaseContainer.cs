// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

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
		[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = "A method is the public API the modules implement.")]
		[NotNull]
		string GetConnectionString();
	}
}
