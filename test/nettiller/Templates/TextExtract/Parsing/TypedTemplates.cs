// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// The catalog and the templates, in the template syntax of the engine, that the typed transport tests run in memory: templates of format version 2 with typed fields, a template that
/// repeats a version 1 template under a version 2 header, sets that mix the two versions, and the device output of each. The platform of every entry is <see cref="PLATFORM"/>.
/// </summary>
internal static class TypedTemplates
{
	/// <summary>The platform of every entry of <see cref="CATALOG"/>.</summary>
	internal const string PLATFORM = "lab_os";

	/// <summary>The command of the template that has a column of each type.</summary>
	internal const string ALL_TYPES_COMMAND = "show typed";

	/// <summary>The command of the version 1 template that reads interfaces.</summary>
	internal const string PLAIN_V1_COMMAND = "show plain-v1";

	/// <summary>The command of the same template under a version 2 header, with no typed field.</summary>
	internal const string PLAIN_V2_COMMAND = "show plain-v2";

	/// <summary>The command of the template that has a typed column, an untyped column and a list column.</summary>
	internal const string LISTS_COMMAND = "show lists";

	/// <summary>The command of the set whose first template is of version 1 and declares a column that its second template of version 2 declares typed.</summary>
	internal const string MIXED_COMMAND = "show mixed";

	/// <summary>The command of the set whose first template is of version 2 and declares a column that its second template of version 1 declares untyped.</summary>
	internal const string MIXED_REVERSED_COMMAND = "show reversed";

	/// <summary>The catalog: one entry for each command above.</summary>
	internal const string CATALOG =
		"catalog 1\n"
		+ "entry `lab_os` `show typed` uses typed_all\n"
		+ "entry `lab_os` `show plain-v1` uses plain_v1\n"
		+ "entry `lab_os` `show plain-v2` uses plain_v2\n"
		+ "entry `lab_os` `show lists` uses typed_lists\n"
		+ "entry `lab_os` `show mixed` uses mixed_base, mixed_extra\n"
		+ "entry `lab_os` `show reversed` uses reversed_base, reversed_extra\n";

	/// <summary>
	/// Device output for the template <c>typed_all</c>: a row with a valid text in every column (the integer is written with leading zeros, the address and the hardware address in other forms than their canonical
	/// ones), a row with a name only, and a row whose texts are all invalid for their types.
	/// </summary>
	internal const string ALL_TYPES_OUTPUT =
		"row-a 007 18446744073709551615 yes 10.0.0.1 2001:DB8:0:0:0:0:0:1 AABB.CCDD.EEFF 1w2d 10KB\n"
		+ "row-b only\n"
		+ "row-c bad bad maybe 300.1.1.1 zzz nothex 5minutes 1.5K\n";

	/// <summary>Device output for the template <c>plain_v1</c> and for the same template under a version 2 header: two interfaces, the first with two addresses and the second with none.</summary>
	internal const string INTERFACES_OUTPUT = "eth0 is up\n  address 10.0.0.1\n  address 10.0.0.2\neth1 is down\n";

	/// <summary>Device output for the template <c>typed_lists</c>: the first interface has a speed, a note and two tags, the second a tag and a text that is not a speed, the third nothing but a name.</summary>
	internal const string LISTS_OUTPUT = "if eth0 1000\nnote primary\ntag red\ntag blue\nif eth1 fast\ntag green\nif eth2\n";

	/// <summary>Device output for both mixed sets: two items, and a second line for the first item only.</summary>
	internal const string MIXED_OUTPUT = "base 1 100\nbase 2 200\next 1 999 4\n";

	/// <summary>The template sources by name.</summary>
	internal static readonly IReadOnlyDictionary<string, string> TEMPLATES = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["typed_all"] =
			"textextract 2\n"
			+ "field NAME `\\S+`\n"
			+ "field INT_V `\\S+` as int\n"
			+ "field UINT_V `\\S+` as uint\n"
			+ "field BOOL_V `\\S+` as bool\n"
			+ "field IPV4_V `\\S+` as ipv4\n"
			+ "field IPV6_V `\\S+` as ipv6\n"
			+ "field MAC_V `\\S+` as mac\n"
			+ "field DUR_V `\\S+` as duration\n"
			+ "field BYTES_V `\\S+` as bytes\n"
			+ "state Start\n"
			+ "  match `{{NAME}}\\s+{{INT_V}}\\s+{{UINT_V}}\\s+{{BOOL_V}}\\s+{{IPV4_V}}\\s+{{IPV6_V}}\\s+{{MAC_V}}\\s+{{DUR_V}}\\s+{{BYTES_V}}\\s*$` then emit\n"
			+ "  match `{{NAME}}\\s+only\\s*$` then emit\n",
		["plain_v1"] = InterfacesTemplate("textextract 1"),
		["plain_v2"] = InterfacesTemplate("textextract 2"),
		["typed_lists"] =
			"textextract 2\n"
			+ "field NAME `\\S+`\n"
			+ "field SPEED `\\S+` as uint\n"
			+ "field NOTE `\\S+`\n"
			+ "field TAGS `\\S+` collect\n"
			+ "state Start\n"
			+ "  match `if\\s+` then emit, fall-through\n"
			+ "  match `if\\s+{{NAME}}\\s+{{SPEED}}\\s*$`\n"
			+ "  match `if\\s+{{NAME}}\\s*$`\n"
			+ "  match `note\\s+{{NOTE}}\\s*$`\n"
			+ "  match `tag\\s+{{TAGS}}\\s*$`\n",
		["mixed_base"] =
			"textextract 1\n"
			+ "field ID `\\d+` key\n"
			+ "field SPEED `\\S+`\n"
			+ "state Start\n"
			+ "  match `base\\s+{{ID}}\\s+{{SPEED}}\\s*$` then emit\n",
		["mixed_extra"] =
			"textextract 2\n"
			+ "field ID `\\d+` key\n"
			+ "field SPEED `\\S+` as uint\n"
			+ "field LINKS `\\S+` as int\n"
			+ "state Start\n"
			+ "  match `ext\\s+{{ID}}\\s+{{SPEED}}\\s+{{LINKS}}\\s*$` then emit\n",
		["reversed_base"] =
			"textextract 2\n"
			+ "field ID `\\d+` key\n"
			+ "field SPEED `\\S+` as uint\n"
			+ "state Start\n"
			+ "  match `base\\s+{{ID}}\\s+{{SPEED}}\\s*$` then emit\n",
		["reversed_extra"] =
			"textextract 1\n"
			+ "field ID `\\d+` key\n"
			+ "field SPEED `\\S+`\n"
			+ "field NOTE `\\S+`\n"
			+ "state Start\n"
			+ "  match `ext\\s+{{ID}}\\s+{{SPEED}}\\s+{{NOTE}}\\s*$` then emit\n",
	};

	/// <summary>Creates a template provider over <see cref="CATALOG"/> and <see cref="TEMPLATES"/>.</summary>
	/// <returns>The provider.</returns>
	internal static LibraryTemplateProvider Provider() => InMemoryTemplates.Provider(CATALOG, TEMPLATES);

	/// <summary>Creates a parser over <see cref="CATALOG"/> and <see cref="TEMPLATES"/>.</summary>
	/// <returns>The parser.</returns>
	internal static TextExtractCliOutputParser Parser() => new(Provider());

	/// <summary>
	/// Creates a template provider whose one template has a name column and one column of the given type, and whose one command is <c>show one</c>: a line with a name and a value gives both
	/// columns, and a line with a name alone gives the name and leaves the typed cell empty.
	/// </summary>
	/// <param name="type">The type word of the template, for example <c>int</c>.</param>
	/// <returns>The provider.</returns>
	internal static LibraryTemplateProvider SingleTypeProvider(string type)
	{
		ArgumentNullException.ThrowIfNull(type);

		Dictionary<string, string> templates = new(StringComparer.Ordinal)
		{
			["one_typed"] =
				"textextract 2\n"
				+ "field NAME `\\S+`\n"
				+ "field VALUE `\\S+` as " + type + "\n"
				+ "state Start\n"
				+ "  match `{{NAME}}\\s+{{VALUE}}\\s*$` then emit\n"
				+ "  match `{{NAME}}\\s*$` then emit\n",
		};
		return InMemoryTemplates.Provider("catalog 1\nentry `lab_os` `show one` uses one_typed\n", templates);
	}

	private static string InterfacesTemplate(string header) =>
		header + "\n"
		+ "field NAME `\\S+` required\n"
		+ "field STATUS `up|down`\n"
		+ "field ADDRESSES `\\d+(?:\\.\\d+){3}` collect\n"
		+ "state Start\n"
		+ "  match `\\S` then emit, fall-through\n"
		+ "  match `{{NAME}}\\s+is\\s+{{STATUS}}\\s*$`\n"
		+ "  match `\\s+address\\s+{{ADDRESSES}}\\s*$`\n";
}
