// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Model;

/// <summary>
/// A standard tag whose string is computed.
/// </summary>
/// <param name="at">Where the tag starts.</param>
/// <param name="name">The name of the tag.</param>
/// <param name="argument">What computes the string.</param>
internal sealed class LodeStandardTag(TextPosition at, string name, LodeDeferred argument) : LodeDeferred(at, argument.Height + 1)
{
	/// <summary>Gets the name of the tag.</summary>
	/// <value>The name without the <c>@</c>.</value>
	public string Name { get; } = name;

	/// <summary>Gets what computes the string.</summary>
	/// <value>A part of the tree.</value>
	public LodeDeferred Argument { get; } = argument;
}
