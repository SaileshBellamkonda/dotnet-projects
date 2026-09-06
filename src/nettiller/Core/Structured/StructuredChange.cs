// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// One difference between two documents, as <see cref="StructuredDiff.Compare(JsonNode, JsonNode, StructuredDiffOptions)"/> reports it.
/// </summary>
/// <remarks>
/// <para>
/// Both pointers are RFC 6901 pointers and each is valid in its own document (after the exclusions of the options were applied), which matters for keyed rows and unordered lists, where the same node sits at a different index on each
/// side. The values are clones: they have no parent, so they can be added to another tree, and changing a document afterwards does not change them.
/// </para>
/// <para>
/// A value can hold a secret, and so can a row key (it is made of values). <see cref="ToString"/> therefore prints the kind and the pointers, never a value or a row key; render the values deliberately, after redaction, when they
/// have to be shown.
/// </para>
/// </remarks>
public sealed record StructuredChange
{
	/// <summary>Gets what happened to the node.</summary>
	/// <value>The kind of the change.</value>
	public required StructuredChangeKind Kind { get; init; }

	/// <summary>Gets the pointer of the node in the old document.</summary>
	/// <value>An RFC 6901 pointer (the empty text for the document itself); <see langword="null"/> for an added node.</value>
	public string? OldPath { get; init; }

	/// <summary>Gets the pointer of the node in the new document.</summary>
	/// <value>An RFC 6901 pointer (the empty text for the document itself); <see langword="null"/> for a removed node.</value>
	public string? NewPath { get; init; }

	/// <summary>Gets the key of the row the node belongs to.</summary>
	/// <value>
	/// The key of the innermost keyed row that contains the node (or is the node), written as <c>pointer=value</c> for each key component, separated by a comma and a space, with strings quoted; <see langword="null"/> when the
	/// node is not inside a keyed row. Contains values: do not log it.
	/// </value>
	public string? RowKey { get; init; }

	/// <summary>Gets a clone of the node in the old document.</summary>
	/// <value>A clone of the node, without the excluded members; <see langword="null"/> for an added node and also for the JSON null (tell them apart with <see cref="Kind"/>).</value>
	public JsonNode? OldValue { get; init; }

	/// <summary>Gets a clone of the node in the new document.</summary>
	/// <value>A clone of the node, without the excluded members; <see langword="null"/> for a removed node and also for the JSON null (tell them apart with <see cref="Kind"/>).</value>
	public JsonNode? NewValue { get; init; }

	/// <summary>Returns a description of the change that contains neither a value nor the row key.</summary>
	/// <returns>The kind and the pointers, and whether the change belongs to a keyed row.</returns>
	public override string ToString()
		=> string.Create(CultureInfo.InvariantCulture, $"StructuredChange {{ Kind = {Kind}, OldPath = {OldPath}, NewPath = {NewPath}, Keyed = {RowKey is not null} }}");
}
