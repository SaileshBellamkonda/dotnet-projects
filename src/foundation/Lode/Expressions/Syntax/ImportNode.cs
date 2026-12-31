// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// An <c>import</c> entry.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="reference">The reference.</param>
/// <param name="referenceAt">Where the reference stands.</param>
/// <param name="alias">The declared name.</param>
internal sealed class ImportNode(TextPosition at, string reference, TextPosition referenceAt, string alias) : LodeDeferred(at, 1)
{
	/// <summary>Gets the reference.</summary>
	/// <value>As written.</value>
	public string Reference { get; } = reference;

	/// <summary>Gets where the reference stands.</summary>
	/// <value>The position of its string.</value>
	public TextPosition ReferenceAt { get; } = referenceAt;

	/// <summary>Gets the declared name.</summary>
	/// <value>The name after <c>as</c>.</value>
	public string Alias { get; } = alias;

	/// <inheritdoc/>
	public override bool IsEntry => true;
}
