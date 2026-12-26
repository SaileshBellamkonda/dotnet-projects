// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using JetBrains.Annotations;

	/// <summary>
	/// Indicates the file system for file operations.
	/// </summary>
	[PublicAPI]
	public enum FileSystem
	{
		/// <summary>
		/// The test host file system.
		/// </summary>
		Host = 0,

		/// <summary>
		/// The container file system.
		/// </summary>
		Container = 1,
	}
}
