// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Diagnostics.CodeAnalysis;

	using JetBrains.Annotations;

	/// <summary>
	/// Provides host specific operation system information to start Docker container.
	/// </summary>
	public interface IOperatingSystem
	{
		/// <summary>
		/// Modifies a string-path that it matches the operating system directory separator.
		/// </summary>
		/// <param name="path">Path to normalize.</param>
		/// <returns>Normalized path.</returns>
		[PublicAPI]
		[return: NotNullIfNotNull(nameof(path))]
		string? NormalizePath([CanBeNull] string? path);
	}
}
