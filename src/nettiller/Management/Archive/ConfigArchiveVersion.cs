// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// One stored version of a device configuration.
/// </summary>
/// <remarks>
/// A version never changes. Where it stands in its history is the order in which it was added.
/// </remarks>
public sealed record ConfigArchiveVersion
{
	/// <summary>Gets the id that the store gave the version.</summary>
	/// <value>The version id.</value>
	public required string VersionId { get; init; }

	/// <summary>Gets the entry that the version holds.</summary>
	/// <value>The entry as it was added.</value>
	public required ConfigArchiveEntry Entry { get; init; }
}
