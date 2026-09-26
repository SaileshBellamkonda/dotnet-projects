// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The arguments of the <c>convert</c> command as the command line gave them, before any of them is checked against the
/// file system.
/// </summary>
internal sealed record ConvertArguments
{
	/// <summary>
	/// Gets the directory that holds the vendored copy of the legacy collection.
	/// </summary>
	internal required string SourceDirectory { get; init; }

	/// <summary>
	/// Gets the directory the bundle is written to; it is created when it does not exist.
	/// </summary>
	internal required string OutputDirectory { get; init; }

	/// <summary>
	/// Gets the release tag given with <c>--tag</c>, verbatim, or <see langword="null"/> when the option was not given.
	/// </summary>
	internal string? Tag { get; init; }

	/// <summary>
	/// Gets the text put before a legacy file name to form the source path of the change notice.
	/// </summary>
	/// <value><see cref="BundleNames.DEFAULT_SOURCE_PREFIX"/> unless <c>--source-prefix</c> was given.</value>
	internal string SourcePrefix { get; init; } = BundleNames.DEFAULT_SOURCE_PREFIX;

	/// <summary>
	/// Gets the path of the platform file given with <c>--platforms</c>, verbatim, or <see langword="null"/> when the option was not
	/// given. Without it the whole converted collection is written.
	/// </summary>
	internal string? PlatformsFile { get; init; }
}
