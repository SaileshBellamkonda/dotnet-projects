// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// The words of the template language that the reader recognizes.
/// </summary>
internal static class Keywords
{
	/// <summary>The header keyword.</summary>
	internal const string TEXTEXTRACT = "textextract";

	/// <summary>The directive that declares a field.</summary>
	internal const string FIELD = "field";

	/// <summary>The directive that sets the end-of-input policy.</summary>
	internal const string AT_END = "at-end";

	/// <summary>The directive that opens a state.</summary>
	internal const string STATE = "state";

	/// <summary>The directive that declares a rule.</summary>
	internal const string MATCH = "match";

	/// <summary>The keyword that introduces the actions of a rule.</summary>
	internal const string THEN = "then";

	/// <summary>The record action that closes the pending record, and an at-end policy.</summary>
	internal const string EMIT = "emit";

	/// <summary>The at-end policy that leaves the pending record unemitted.</summary>
	internal const string DISCARD = "discard";

	/// <summary>The record action that clears the non-carried cells.</summary>
	internal const string RESET = "reset";

	/// <summary>The record action that clears every cell.</summary>
	internal const string RESET_ALL = "reset-all";

	/// <summary>The flow action that offers the line to the next rule.</summary>
	internal const string FALL_THROUGH = "fall-through";

	/// <summary>The flow action that changes the state.</summary>
	internal const string GOTO = "goto";

	/// <summary>The flow action that stops reading and drops the pending record.</summary>
	internal const string STOP = "stop";

	/// <summary>The flow action that stops reading and applies the end-of-input policy.</summary>
	internal const string FINISH = "finish";

	/// <summary>The flow action that fails the extraction.</summary>
	internal const string ABORT = "abort";

	/// <summary>The field option that keeps a cell across records.</summary>
	internal const string CARRY = "carry";

	/// <summary>The field option that fills earlier rows.</summary>
	internal const string BACKFILL = "backfill";

	/// <summary>The field option that makes a field a list.</summary>
	internal const string COLLECT = "collect";

	/// <summary>The field option that makes a field mandatory for a record.</summary>
	internal const string REQUIRED = "required";

	/// <summary>The field option that makes a field part of the join key.</summary>
	internal const string KEY = "key";

	/// <summary>The field option that names the text of an absent list item.</summary>
	internal const string PLACEHOLDER = "placeholder";

	/// <summary>The field option, in a template of format version 2 or later, that names the type of a field.</summary>
	internal const string AS = "as";

	/// <summary>The field option, in a template of format version 3, that gives the text of a cell that stayed empty.</summary>
	internal const string DEFAULT = "default";

	/// <summary>
	/// The directive, in a template of format version 3, that declares a named pattern. It is a keyword at the start of a line only and
	/// is not reserved, so a field or a state may be named like it.
	/// </summary>
	internal const string FRAGMENT = "fragment";

	/// <summary>The directive, in a template of format version 2 or later, that opens an example.</summary>
	internal const string EXAMPLE = "example";

	/// <summary>The clause, in a template of format version 2 or later, that gives one line of the input of an example.</summary>
	internal const string INPUT = "input";

	/// <summary>The clause, in a template of format version 2 or later, that gives one expected record of an example.</summary>
	internal const string EXPECT = "expect";

	/// <summary>The list of directive keywords as it appears in the message of an expected keyword.</summary>
	internal const string TEMPLATE_DIRECTIVES = "textextract, field, at-end, state, match";

	/// <summary>The header keyword of a catalog.</summary>
	internal const string CATALOG = "catalog";

	/// <summary>The catalog directive that declares an entry.</summary>
	internal const string ENTRY = "entry";

	/// <summary>The word of an entry that introduces its template names.</summary>
	internal const string USES = "uses";

	/// <summary>The list of directive keywords of a catalog as it appears in the message of an expected keyword.</summary>
	internal const string CATALOG_DIRECTIVES = "catalog, entry";

	/// <summary>
	/// Determines whether a word is reserved and so cannot be a field or state name.
	/// </summary>
	/// <param name="word">The word to test, compared case-sensitively.</param>
	/// <returns><see langword="true"/> when the word is a keyword, a clause keyword, an action, an option or reserved for later versions.</returns>
	internal static bool IsReserved(string word) => word is
		TEXTEXTRACT or FIELD or AT_END or STATE or MATCH
		or THEN or EMIT or DISCARD
		or RESET or RESET_ALL or FALL_THROUGH or GOTO or STOP or FINISH or ABORT
		or CARRY or BACKFILL or COLLECT or REQUIRED or KEY or PLACEHOLDER
		or "type" or "as" or "include" or DEFAULT or "import" or "catalog" or "entry" or "uses";

	/// <summary>
	/// Determines whether a word is one of the actions of a rule.
	/// </summary>
	/// <param name="word">The word to test, compared case-sensitively.</param>
	/// <returns><see langword="true"/> when the word names an action.</returns>
	internal static bool IsAction(string word) => word is
		EMIT or RESET or RESET_ALL or FALL_THROUGH or GOTO or STOP or FINISH or ABORT;

	/// <summary>
	/// Determines whether a word is one of the record actions of a rule.
	/// </summary>
	/// <param name="word">The word to test, compared case-sensitively.</param>
	/// <returns><see langword="true"/> for <c>emit</c>, <c>reset</c> and <c>reset-all</c>.</returns>
	internal static bool IsRecordAction(string word) => word is EMIT or RESET or RESET_ALL;
}
