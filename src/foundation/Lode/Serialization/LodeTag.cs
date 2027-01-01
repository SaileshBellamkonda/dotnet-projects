// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// A tag under which the registry of a base type holds a type.
/// </summary>
/// <param name="tag">The tag that writers emit.</param>
/// <param name="readAliases">The further tags that readers accept.</param>
/// <remarks>
/// <para>
/// Supports the code that the source generator emits. It is not for direct use.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class LodeTag(string tag, params IReadOnlyList<string> readAliases)
{
	/// <summary>Gets the tag that writers emit.</summary>
	/// <value>The tag.</value>
	public string Tag { get; } = tag;

	/// <summary>Gets the further tags that readers accept.</summary>
	/// <value>Possibly empty.</value>
	public IReadOnlyList<string> ReadAliases { get; } = readAliases;
}
