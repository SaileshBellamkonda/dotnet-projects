// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Workflow.Definitions;

// Builds the documents of the parser tests. The shapes follow the definition format: a document with format, name and
// body, and nodes that name their kind.
internal static class DefinitionJson
{
	internal static string Document(string nodes) => $$"""{ "format": 1, "name": "team/order", "body": [ {{nodes}} ] }""";

	internal static string Set(string id) => $$"""{ "id": "{{id}}", "kind": "set", "values": { "x": "input.x" } }""";

	// A chain of nodes, each the only child of the one before. The innermost node is a set node, so the nesting depth of the
	// nodes is the number of levels.
	internal static string Nested(int levels, Func<string, string, string> wrap)
	{
		string node = Set("leaf");

		for (int level = levels - 1; level >= 1; level--)
		{
			node = wrap(level.ToString(CultureInfo.InvariantCulture), node);
		}

		return node;
	}

	internal static string Sequence(string id, string child) => $$"""{ "id": "s{{id}}", "kind": "sequence", "body": [ {{child}} ] }""";

	// A switch adds four levels of JSON for one level of nodes, the most of any kind.
	internal static string Switch(string id, string child)
		=> $$"""{ "id": "w{{id}}", "kind": "switch", "cases": [ { "when": "input.x", "body": [ {{child}} ] } ] }""";

	internal static string Catch(string id, string child)
		=> $$"""{ "id": "c{{id}}", "kind": "step", "name": "Demo/Run", "version": "V1", "catch": [ {{child}} ] }""";

	internal static string Sets(int count)
		=> string.Join(',', Enumerable.Range(0, count).Select(static index => Set("n" + index.ToString(CultureInfo.InvariantCulture))));
}
