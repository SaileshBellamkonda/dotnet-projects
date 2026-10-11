// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Shared;

/// <summary>
/// The templates of the vectors of Appendix E for template sets, catalogs and libraries, written once. A name says the fields
/// (in declaration order) and whether the template has a <c>key</c> field: <c>KEYED_</c> when it has, <c>UNKEYED_</c> when it has none.
/// </summary>
internal static class TemplateTexts
{
	/// <summary>The first template of E.TX2002 and E.TX2003: key <c>ID</c>, field <c>NAME</c>.</summary>
	internal const string KEYED_ID_NAME = """
		textextract 1
		field ID `\d+` key
		field NAME `\S+`
		state Start
				match `{{ID}}\s+{{NAME}}` then emit
		""";

	/// <summary>A template with key <c>ID</c> and field <c>IP</c> (E.TX2002.b, E.TX2002.d, E.LIBRARY-1).</summary>
	internal const string KEYED_ID_IP = """
		textextract 1
		field ID `\d+` key
		field IP `\S+`
		state Start
				match `{{ID}}\s+{{IP}}` then emit
		""";

	/// <summary>The second template of E.SETRUN-1 and E.SETRUN-2: key <c>ID</c>, field <c>IP</c>, and a rule that aborts on <c>x</c> (template line 6).</summary>
	internal const string KEYED_ID_IP_ABORTING = """
		textextract 1
		field ID `\d+` key
		field IP `\S+`
		state Start
				match `{{ID}}\s+{{IP}}` then emit
				match `x` then abort "boom"
		""";

	/// <summary>The second template of E.TX2002: no key, fields <c>CODE</c> and <c>IP</c>.</summary>
	internal const string UNKEYED_CODE_IP = """
		textextract 1
		field CODE `\d+`
		field IP `\S+`
		state Start
				match `{{CODE}}\s+{{IP}}` then emit
		""";

	/// <summary>The first template of E.TX2002.b: no key, one field <c>CODE</c>.</summary>
	internal const string UNKEYED_CODE = """
		textextract 1
		field CODE `\d+`
		state Start
				match `{{CODE}}` then emit
		""";

	/// <summary>The first template of E.TX2002.d and the second of E.TX2002.e: no key, fields <c>CODE</c> and <c>NAME</c>.</summary>
	internal const string UNKEYED_CODE_NAME = """
		textextract 1
		field CODE `\d+`
		field NAME `\S+`
		state Start
				match `{{CODE}}\s+{{NAME}}` then emit
		""";

	/// <summary>The third template of E.TX2002.d: key <c>SLOT</c>, field <c>PORT</c>.</summary>
	internal const string KEYED_SLOT_PORT = """
		textextract 1
		field SLOT `\d+` key
		field PORT `\S+`
		state Start
				match `{{SLOT}}\s+{{PORT}}` then emit
		""";

	/// <summary>The second template of E.TX2003: keys <c>ID</c> and <c>SLOT</c>.</summary>
	internal const string KEYED_ID_SLOT = """
		textextract 1
		field ID `\d+` key
		field SLOT `\d+` key
		state Start
				match `{{ID}}\s+{{SLOT}}` then emit
		""";

	/// <summary>The first template of E.SETRUN-3 to E.SETRUN-5: key <c>ID</c> alone.</summary>
	internal const string KEYED_ID = """
		textextract 1
		field ID `\d+` key
		state Start
				match `{{ID}}` then emit
		""";

	/// <summary>The second template of E.SETRUN-3 and E.SETRUN-5: key <c>ID</c>, field <c>TAG</c>.</summary>
	internal const string KEYED_ID_TAG = """
		textextract 1
		field ID `\d+` key
		field TAG `\S*`
		state Start
				match `{{ID}}\s*{{TAG}}` then emit
		""";

	/// <summary>The templates of the set of D.19 and the text they run over.</summary>
	internal const string HOSTS = """
		textextract 1

		field ID    `\d+`  key
		field NAME  `\S+`

		state Start
				match `host\s+{{ID}}\s+{{NAME}}` then emit
		""";

	/// <summary>The second template of D.19.</summary>
	internal const string ADDRESSES = """
		textextract 1

		field ID  `\d+`  key
		field IP  `\S+`  collect

		state Start
				match `ip\s+{{ID}}\s+{{IP}}` then emit
		""";

	/// <summary>The text of D.19.</summary>
	internal const string HOSTS_AND_ADDRESSES_TEXT = """
		host 1 a
		host 2 b
		host 1 c
		ip 1 10.0.0.1
		ip 3 10.0.0.3
		ip 1 10.0.0.9
		""";
}
