// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// What an <see cref="IConfigArchiveStore"/> did with an entry.
/// </summary>
public enum ConfigArchiveAddStatus
{
	/// <summary>A new version was stored.</summary>
	Added = 0,

	/// <summary>The entry equals the latest version in hash and text, so no version was stored.</summary>
	Unchanged = 1,
}
