// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The outcome of <see cref="IConfigArchiveStore.AddAsync"/>.
/// </summary>
public sealed record ConfigArchiveAddResult
{
	/// <summary>Gets what the store did.</summary>
	/// <value>Whether a version was added.</value>
	public required ConfigArchiveAddStatus Status { get; init; }

	/// <summary>Gets the version that holds the content of the entry.</summary>
	/// <value>The id of the new version, or of the latest version when nothing was added.</value>
	public required string VersionId { get; init; }
}
