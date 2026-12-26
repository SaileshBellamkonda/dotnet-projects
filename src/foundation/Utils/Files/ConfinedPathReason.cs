// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>Why <see cref="ConfinedPathResolver"/> refused a path.</summary>
public enum ConfinedPathReason
{
	/// <summary>No root is configured, so every path is refused.</summary>
	NoRoots,

	/// <summary>The path is not fully qualified.</summary>
	NotAbsolute,

	/// <summary>The path, or what a link on it points to, lies outside every configured root.</summary>
	OutsideRoots,

	/// <summary>The path is to be written and lies in a read-only root, directly or through a link.</summary>
	ReadOnlyRoot,

	/// <summary>The path goes through more nested links than the resolver follows.</summary>
	TooManyLinks,

	/// <summary>A link or other reparse point on the path has a target that cannot be read.</summary>
	UnresolvableLink,
}
