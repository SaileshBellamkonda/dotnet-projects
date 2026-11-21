// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// The tiny catalog and the templates, in the template syntax of the engine, that the parser tests run in memory, with the device output each of them is
/// meant for. The platform of every entry is <see cref="PLATFORM"/>.
/// </summary>
internal static class ParsingTemplates
{
	/// <summary>The platform of every entry of <see cref="CATALOG"/>.</summary>
	internal const string PLATFORM = "lab_os";

	/// <summary>A text that stands for a secret of the device: it must never come back in an error text.</summary>
	internal const string SECRET = "hunter2-s3cr3t";

	/// <summary>The catalog: the command of each entry is the name of the template, preceded by <c>show </c>.</summary>
	internal const string CATALOG =
		"catalog 1\n"
		+ "entry `lab_os` `show interfaces` uses interfaces\n"
		+ "entry `lab_os` `show abort` uses aborting\n"
		+ "entry `lab_os` `show unmatched` uses unmatched\n"
		+ "entry `lab_os` `show quiet` uses quiet\n"
		+ "entry `lab_os` `show broken` uses broken\n"
		+ "entry `lab_os` `show missing` uses absent\n"
		+ "entry `lab_os` `show slow` uses slow\n"
		+ "entry `lab_os` `show many` uses many\n"
		+ "entry `lab_os` `show joined` uses base, tags\n"
		+ "entry `lab_os` `show half` uses base, absent\n";

	/// <summary>The name of the template that reads interfaces; its fields are in upper case, one of them is a list.</summary>
	internal const string INTERFACES = "interfaces";

	/// <summary>The name of a template that aborts on any line it does not know.</summary>
	internal const string ABORTING = "aborting";

	/// <summary>The name of a template that matches no line of the output it is given.</summary>
	internal const string UNMATCHED = "unmatched";

	/// <summary>The name of a template that matches every line but never emits a record.</summary>
	internal const string QUIET = "quiet";

	/// <summary>The name of a template that has an error.</summary>
	internal const string BROKEN = "broken";

	/// <summary>The name of a template that backtracks without end on the output <see cref="SLOW_OUTPUT"/>.</summary>
	internal const string SLOW = "slow";

	/// <summary>The name of a template that emits a record for every line.</summary>
	internal const string MANY = "many";

	/// <summary>The name of the base template of a set: it has the key field <c>ID</c>.</summary>
	internal const string BASE = "base";

	/// <summary>The name of the second template of a set: it has the key field <c>ID</c> and a list field.</summary>
	internal const string TAGS = "tags";

	/// <summary>Device output for the template <see cref="INTERFACES"/>: two interfaces, the first with two addresses and the second with none.</summary>
	internal const string INTERFACES_OUTPUT = "eth0 is up\n  address 10.0.0.1\n  address 10.0.0.2\neth1 is down\n";

	/// <summary>Device output for the set of <see cref="BASE"/> and <see cref="TAGS"/>: two items, and a tag for the first one only.</summary>
	internal const string JOINED_OUTPUT = "base 1 alpha\nbase 2 beta\ntag 1 red\n";

	/// <summary>Device output on which the template <see cref="SLOW"/> exceeds any match timeout: fifty letters <c>a</c> and a <c>c</c>.</summary>
	internal const string SLOW_OUTPUT = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaac\n";

	/// <summary>The template sources by name.</summary>
	internal static readonly IReadOnlyDictionary<string, string> TEMPLATES = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		[INTERFACES] =
			"textextract 1\n"
			+ "field NAME `\\S+` required\n"
			+ "field STATUS `up|down`\n"
			+ "field ADDRESSES `\\d+\\.\\d+\\.\\d+\\.\\d+` collect\n"
			+ "state Start\n"
			+ "  match `\\S` then emit, fall-through\n"
			+ "  match `{{NAME}}\\s+is\\s+{{STATUS}}\\s*$`\n"
			+ "  match `\\s+address\\s+{{ADDRESSES}}\\s*$`\n",
		[ABORTING] =
			"textextract 1\n"
			+ "field NAME `\\S+`\n"
			+ "state Start\n"
			+ "  match `{{NAME}}\\s+ok\\s*$` then emit\n"
			+ "  match `.` then abort \"unexpected line\"\n",
		[UNMATCHED] =
			"textextract 1\n"
			+ "field NAME `\\S+`\n"
			+ "state Start\n"
			+ "  match `NEVER\\s+{{NAME}}` then emit\n",
		[QUIET] =
			"textextract 1\n"
			+ "field NAME `\\S+`\n"
			+ "at-end discard\n"
			+ "state Start\n"
			+ "  match `{{NAME}}`\n",
		[BROKEN] = "textextract 4\n",
		[SLOW] =
			"textextract 1\n"
			+ "field X `(a|aa)+`\n"
			+ "state S\n"
			+ "  match `{{X}}(?=b)`\n",
		[MANY] =
			"textextract 1\n"
			+ "field V `\\S+`\n"
			+ "state Start\n"
			+ "  match `{{V}}` then emit\n",
		[BASE] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "field NAME `\\S+`\n"
			+ "state Start\n"
			+ "  match `base\\s+{{ID}}\\s+{{NAME}}` then emit\n",
		[TAGS] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "field TAGS `\\S+` collect\n"
			+ "state Start\n"
			+ "  match `tag\\s+{{ID}}\\s+{{TAGS}}` then emit\n",
	};
}
