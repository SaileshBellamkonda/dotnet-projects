// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Specifies what happens to the pending record when the input ends or a rule says <c>finish</c>.
/// </summary>
/// <remarks>
/// <para>
/// The behavior is set by the <c>at-end</c> directive of a template; the default is <see cref="Emit"/>.
/// </para>
/// </remarks>
public enum AtEndBehavior
{
	/// <summary>
	/// An <c>emit</c> action is performed on the pending record.
	/// </summary>
	Emit = 0,

	/// <summary>
	/// The pending record is left unemitted.
	/// </summary>
	Discard = 1,
}
