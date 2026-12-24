// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Extension methods on the NetTiller builder that select where the configuration archive keeps its versions.
/// </summary>
public static class ConfigArchiveBuilderExtensions
{
	/// <summary>Uses a Git repository below a directory as the configuration archive.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="rootDirectory">The directory of the archive.</param>
	/// <param name="configure">Changes the archive options, or <see langword="null"/> to keep the defaults.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	public static INetTillerBuilder UseGitArchive(this INetTillerBuilder builder, string rootDirectory, Action<ConfigArchiveOptions>? configure = null) =>
		throw new NotImplementedException();

	/// <summary>Uses a store of the host as the configuration archive.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="store">The store.</param>
	/// <param name="configure">Changes the archive options, or <see langword="null"/> to keep the defaults.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	public static INetTillerBuilder UseArchive(this INetTillerBuilder builder, IConfigArchiveStore store, Action<ConfigArchiveOptions>? configure = null) =>
		throw new NotImplementedException();
}
