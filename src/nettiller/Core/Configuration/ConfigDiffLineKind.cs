// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The role of one line in a <see cref="ConfigDiffHunk"/>.
/// </summary>
/// <remarks>
/// <para>
/// Each <see cref="ConfigDiffLine"/> carries one kind. <see cref="Context"/> lines are the unchanged lines kept around a change (see
/// <see cref="ConfigDiffOptions.ContextLines"/>); <see cref="Added"/> and <see cref="Removed"/> lines are the edit script of the comparison, so a modified line is a
/// removed line together with an added one. The unified-diff rendering of <see cref="ConfigDiffResult"/> prefixes the kinds with a space, <c>+</c>, and <c>-</c>
/// respectively.
/// </para>
/// </remarks>
public enum ConfigDiffLineKind
{
	/// <summary>The line is unchanged context.</summary>
	Context = 0,

	/// <summary>The line exists only in the new text.</summary>
	Added = 1,

	/// <summary>The line exists only in the old text.</summary>
	Removed = 2,
}
