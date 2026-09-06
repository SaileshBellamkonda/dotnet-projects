// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Compares two JSON documents structurally: what was added, removed or changed, with a pointer for each in its own document.
/// </summary>
/// <remarks>
/// <para>
/// The documents are <see cref="JsonNode"/> trees, such as the array of row objects that a text-extraction template produces or the reply of a management interface. A <see langword="null"/> document is the JSON null. Objects
/// compare by member name (ordinal, in any order); a member that holds the JSON null is present, so it is never equal to an absent member. Strings compare ordinal, numbers by exact value (the literals <c>1</c>, <c>1.0</c> and <c>1e0</c>
/// are equal, two integers beyond 2^53 are told apart), and a value of another JSON type is a change, so the string <c>"1500"</c> and the number <c>1500</c> differ. Lists compare by position, as unordered, or by key, as
/// <see cref="StructuredDiffOptions"/> says.
/// </para>
/// <para>
/// A typed column, a field that a text-extraction template declares with a type, can appear and disappear from row to row: the typed JSON form of a row omits the member of a cell that is empty or whose text is not valid
/// for the type, so one row can hold the member that another row lacks. A comparison, whichever mode it uses, therefore reports that member as added or removed between two outputs of the same template, and an absent member is never equal
/// to a present one, a member that holds the JSON null included. When the typed column is a component of the key of a keyed list (see <see cref="StructuredDiffOptions.KeyPaths"/>), a row that lacks the member is unkeyed: it pairs by position
/// with the unkeyed rows of the other side instead of being reported as an added or removed member.
/// </para>
/// <para>
/// The result carries the differences as a list of changes with cloned values and, from the same result, as an RFC 6902 patch (see <see cref="StructuredDiffResult"/>). The comparison is pure: it keeps no state, reads the
/// documents without changing them, and a result shares no node with them. The walk is bounded by <see cref="StructuredDiffOptions.MaxDepth"/> and the report by <see cref="StructuredDiffOptions.MaxChanges"/>. A value that is reported is copied whole,
/// so a node nested deeper than the canonical form holds (1,000 levels) is refused instead of copied, wherever it sits.
/// </para>
/// <para>
/// A class and not an extension: the comparison is a function of two documents, as <see cref="ConfigDiff"/> is of two texts. <see cref="StructuredSnapshot"/> hashes the same canonical form, so two documents have equal
/// snapshots exactly when their comparison under the same options is empty.
/// </para>
/// <para>
/// That holds for strings that are valid UTF-16. A string with an unpaired surrogate, which only a tree built in code can hold (decoded text and parsed JSON cannot), is written as the replacement character U+FFFD by the canonical form, so a snapshot, and the
/// matching of unordered lists, cannot tell it from that character, while a comparison by position tells them apart.
/// </para>
/// </remarks>
public static class StructuredDiff
{
	/// <summary>Compares two documents.</summary>
	/// <param name="oldDocument">The old document; <see langword="null"/> is the JSON null.</param>
	/// <param name="newDocument">The new document; <see langword="null"/> is the JSON null.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The differences, in both forms.</returns>
	/// <exception cref="ArgumentException">An option is out of range or malformed (the parameter name is <c>options</c>),
	/// or a document holds a number that is not a valid JSON number and the comparison has to read it: a number that is not
	/// a number or is infinite is refused wherever it is compared, even with itself, and a number with an exponent of more
	/// than 64 digits is refused unless both numbers are written with the same literal.</exception>
	/// <exception cref="InvalidOperationException">A subtree that is compared as one unit (see <see cref="StructuredDiffOptions.MaxDepth"/>), or that is reported as added, removed or changed, is nested deeper than 1,000 levels, the most the canonical form can hold and a result can carry.</exception>
	/// <exception cref="InsufficientExecutionStackException">A document is nested so deeply that the stack of the thread cannot hold the walk.</exception>
	public static StructuredDiffResult Compare(JsonNode? oldDocument, JsonNode? newDocument, StructuredDiffOptions? options = null)
	{
		ResolvedOptions resolved = ResolvedOptions.From(options);
		JsonNode? oldEffective = Pruner.Apply(oldDocument, resolved);
		JsonNode? newEffective = Pruner.Apply(newDocument, resolved);
		using DiffEngine engine = new(resolved);
		return engine.Run(oldEffective, newEffective);
	}
}
