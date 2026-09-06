// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// The outcome of comparing two documents with <see cref="StructuredDiff.Compare(JsonNode, JsonNode, StructuredDiffOptions)"/>, in two forms the consumer chooses from: the list of changes, and an RFC 6902 patch.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Changes"/> lists the differences in the order of the new document (object members and list elements in the order the new document has them) followed, inside each object or list, by what only the old document
/// has, in the order of the old document (the removals come after the additions and changes of the same object or list,
/// not at their old position). The order is deterministic. The comparison stops at
/// <see cref="StructuredDiffOptions.MaxChanges"/> changes: <see cref="IsTruncated"/> is then <see langword="true"/>,
/// <see cref="Changes"/> holds that
/// many changes and the counts describe only these. Values can hold secrets; <see cref="ToString"/> prints counts only.
/// </para>
/// <para>
/// <see cref="ToJsonPatch"/> returns the same differences as an RFC 6902 JSON Patch of <c>add</c>, <c>remove</c> and <c>replace</c> operations. Applied to the old document (after the exclusions of the options), it gives the new document
/// when every list was compared by position. The operations of a list are ordered so that every path stays valid while the patch is applied: the changes inside the elements first, at the indexes of the old list, then the
/// removals from the highest index down, then the additions from the lowest index up, each at its index in the new list. That gives the new list, element for element, for a list compared by position, and for a list compared by key or as unordered as long as the rows or elements
/// that matched keep their relative order (an insertion, a removal or a change in the middle of such a list does not disturb it).
/// </para>
/// <para>
/// The patch has no <c>move</c> operation, which is its documented limit for lists compared by key or as unordered: when rows or elements that matched changed their relative order, the additions are appended with the <c>-</c> index,
/// the matched ones keep their old order, and the patched list holds the new rows and elements but not in the order of the new document. A list that only changed its order gives an empty patch.
/// </para>
/// </remarks>
public sealed record StructuredDiffResult
{
	private readonly IReadOnlyList<PatchOperation> _operations;

	/// <summary>Initializes a result; only the comparison creates one.</summary>
	/// <param name="changes">The changes in report order.</param>
	/// <param name="operations">The patch operations in the order they apply.</param>
	/// <param name="isTruncated">Whether the comparison stopped at the change limit.</param>
	/// <param name="addedCount">The number of added nodes reported.</param>
	/// <param name="removedCount">The number of removed nodes reported.</param>
	/// <param name="changedCount">The number of changed nodes reported.</param>
	internal StructuredDiffResult(IReadOnlyList<StructuredChange> changes, IReadOnlyList<PatchOperation> operations, bool isTruncated, int addedCount, int removedCount, int changedCount)
	{
		Changes = changes;
		_operations = operations;
		IsTruncated = isTruncated;
		AddedCount = addedCount;
		RemovedCount = removedCount;
		ChangedCount = changedCount;
		AreEqual = changes.Count == 0 && !isTruncated;
	}

	/// <summary>Gets whether the two documents are equal under the options.</summary>
	/// <value><see langword="true"/> when there is no change and the comparison was not truncated.</value>
	public bool AreEqual { get; init; }

	/// <summary>Gets whether the comparison stopped at <see cref="StructuredDiffOptions.MaxChanges"/>.</summary>
	/// <value><see langword="true"/> when there are more changes than <see cref="Changes"/> holds.</value>
	public bool IsTruncated { get; init; }

	/// <summary>Gets the number of added nodes in <see cref="Changes"/>.</summary>
	/// <value>A count; the nodes below an added node are not counted separately.</value>
	public int AddedCount { get; init; }

	/// <summary>Gets the number of removed nodes in <see cref="Changes"/>.</summary>
	/// <value>A count; the nodes below a removed node are not counted separately.</value>
	public int RemovedCount { get; init; }

	/// <summary>Gets the number of changed nodes in <see cref="Changes"/>.</summary>
	/// <value>A count.</value>
	public int ChangedCount { get; init; }

	/// <summary>Gets the differences in report order.</summary>
	/// <value>The changes; empty when the documents are equal.</value>
	public IReadOnlyList<StructuredChange> Changes { get; init; }

	/// <summary>Builds the differences as an RFC 6902 JSON Patch.</summary>
	/// <returns>A new array of <c>add</c>, <c>remove</c> and <c>replace</c> operations, in the order they apply; every call returns new nodes that the caller owns.</returns>
	/// <exception cref="InvalidOperationException">The result is truncated, so a patch built from it would be incomplete.</exception>
	/// <remarks>
	/// Paths address the old document after the operations before them were applied, in the old document with the exclusions of the options applied. See the remarks of the type for the order of the operations and the limit for
	/// lists compared by key or as unordered.
	/// </remarks>
	public JsonArray ToJsonPatch()
	{
		if (IsTruncated)
		{
			throw new InvalidOperationException("The comparison result is truncated, so a patch built from it would be incomplete.");
		}

		JsonArray patch = [];
		foreach (PatchOperation operation in _operations)
		{
			JsonObject entry = new()
			{
				["op"] = operation.Kind switch
				{
					PatchOperationKind.Add => "add",
					PatchOperationKind.Remove => "remove",
					_ => "replace",
				},
				["path"] = operation.Path,
			};

			if (operation.Kind != PatchOperationKind.Remove)
			{
				entry["value"] = JsonClones.Clone(operation.Value);
			}

			patch.Add((JsonNode)entry);
		}

		return patch;
	}

	/// <summary>Returns a description of the result that contains no value.</summary>
	/// <returns>The flags and the counts.</returns>
	public override string ToString()
		=> string.Create(CultureInfo.InvariantCulture, $"StructuredDiffResult {{ AreEqual = {AreEqual}, IsTruncated = {IsTruncated}, AddedCount = {AddedCount}, RemovedCount = {RemovedCount}, ChangedCount = {ChangedCount} }}");
}
