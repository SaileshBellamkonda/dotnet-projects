// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Options for <see cref="StructuredDiff.Compare(JsonNode, JsonNode, StructuredDiffOptions)"/> and for <see cref="StructuredSnapshot.Create(JsonNode, StructuredDiffOptions)"/>: what to leave out, how to treat lists, and the bounds.
/// </summary>
/// <remarks>
/// <para>
/// An immutable set of <see langword="init"/>-only settings; both entry points use the defaults when given <see langword="null"/>, and an instance can be shared across calls and threads. A snapshot and a comparison agree
/// when they use the same options: two documents have equal snapshots exactly when their comparison under these options is empty. <see cref="MaxDepth"/> and <see cref="MaxChanges"/> only bound a comparison; a snapshot ignores them
/// but still refuses a value that is out of range.
/// </para>
/// <para>
/// A pointer glob is a JSON Pointer (RFC 6901): the empty text for the document itself, otherwise tokens that each start with a slash, with <c>~1</c> for a slash and <c>~0</c> for a tilde inside a token. A token that is
/// exactly <c>*</c> matches exactly one token, a token that is exactly <c>**</c> matches zero or more tokens, and every other token matches itself, ordinal. A member that is really named <c>*</c> or <c>**</c> therefore cannot be
/// addressed by a glob. Write <c>*</c> for the position in a list, because a glob that names an index only matches the lists that sit at that index.
/// </para>
/// <para>
/// Out-of-range or malformed values are refused by the entry points with an <see cref="ArgumentException"/>: a bound that is not positive, a list mode that is not defined, a null entry, a glob that is not a pointer glob, a key
/// entry without key pointers, and a key pointer that is not a pointer.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record StructuredDiffOptions
{
	/// <summary>The default for <see cref="MaxDepth"/>: the depth to which a parsed JSON document can nest by default.</summary>
	public const int DEFAULT_MAX_DEPTH = 64;

	/// <summary>The default for <see cref="MaxChanges"/>.</summary>
	public const int DEFAULT_MAX_CHANGES = 10_000;

	/// <summary>Gets the names of the object members that are left out wherever they occur.</summary>
	/// <value>Member names, compared ordinal (case matters); <see langword="null"/> or empty for none. The empty name is a valid name.</value>
	/// <remarks>
	/// A member is left out together with everything below it, in both documents, before the comparison starts, so it neither differs nor appears in the values of a change. Typical use: counters and clocks that change on every read.
	/// </remarks>
	public IReadOnlyList<string>? ExcludeKeys { get; init; }

	/// <summary>Gets the pointer globs of the object members that are left out.</summary>
	/// <value>Pointer globs (see the remarks of the type); <see langword="null"/> or empty for none.</value>
	/// <remarks>
	/// A glob is matched against the pointer of each object member in its own document, and a member that matches is left out together with everything below it. Only object members can be left out: a glob that matches a list
	/// element or the document itself has no effect, because dropping an element would shift the pointers of the elements after it. A glob such as <c>/a/**</c> matches <c>/a</c> itself, since <c>**</c> matches zero tokens.
	/// </remarks>
	public IReadOnlyList<string>? ExcludePaths { get; init; }

	/// <summary>Gets how the order of the elements of a list without a key entry is treated.</summary>
	/// <value>A <see cref="StructuredListMode"/>. Defaults to <see cref="StructuredListMode.Positional"/>.</value>
	public StructuredListMode ListMode { get; init; }

	/// <summary>Gets the lists whose rows are paired by key rather than by position.</summary>
	/// <value>
	/// A map from a pointer glob of the list location (the empty text for a list that is the document itself) to the row-relative pointers that make up the key of its rows, in order, so a composite key lists several.
	/// <see langword="null"/> or empty for none. A pointer may be the empty text, which makes the row itself the key (for a list of scalars).
	/// </value>
	/// <remarks>
	/// <para>
	/// The key of a row is the tuple of the scalars (string, number, <see langword="true"/>, <see langword="false"/>) at its key pointers; the type of a scalar is part of the key, so the string <c>"1"</c> and the number <c>1</c> are two
	/// keys. A row is <em>unkeyed</em> when any component is missing, the JSON null, an object or a list. Rows pair by key and are then compared; a row that has no partner is added or removed. Unkeyed rows pair by position with the
	/// unkeyed rows of the other side, and rows that share a key pair in the order they occur. Nothing throws for an odd row: a result is returned for every document.
	/// </para>
	/// <para>
	/// An entry applies to a list when its glob matches the pointer of the list in either document, so the decision is the same in both directions. When several entries apply, the one with the most literal tokens wins and
	/// equal specificity falls to the glob that sorts first (ordinal), whatever the order of the dictionary.
	/// </para>
	/// </remarks>
	public IReadOnlyDictionary<string, IReadOnlyList<string>>? KeyPaths { get; init; }

	/// <summary>Gets the depth from which a subtree is compared as one unit.</summary>
	/// <value>A positive depth, counted in pointer tokens (the document itself is depth 0). Defaults to <see cref="DEFAULT_MAX_DEPTH"/>.</value>
	/// <remarks>An object or list at this depth is not walked: it is equal or it is one <see cref="StructuredChangeKind.Changed"/> change at its own pointer. Equality of the unit follows the same options as the walk.</remarks>
	public int MaxDepth { get; init; } = DEFAULT_MAX_DEPTH;

	/// <summary>Gets the largest number of changes a comparison reports.</summary>
	/// <value>A positive count. Defaults to <see cref="DEFAULT_MAX_CHANGES"/>.</value>
	/// <remarks>Beyond it the comparison stops and the result is flagged <see cref="StructuredDiffResult.IsTruncated"/>; it does not throw.</remarks>
	public int MaxChanges { get; init; } = DEFAULT_MAX_CHANGES;
}
