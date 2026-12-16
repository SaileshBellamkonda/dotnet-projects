// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class FormatVersionTests
{
	/// <summary>Template texts that start with the version 1 header, each followed by the body of the base template.</summary>
	public static TheoryData<string> AcceptedTemplateHeaders => new()
	{
		"textextract 1\n",
		"textextract\t1\n",
		"  textextract \t 1  \n",
		"textextract 1 # the format version\n",
		"# a note\n\n   # another note\ntextextract 1\n",
		"\n\n\ttextextract 1\n",
	};

	/// <summary>Template texts that start with the version 2 header, written with the same whitespace and comments as the version 1 header.</summary>
	public static TheoryData<string> AcceptedVersion2TemplateHeaders => new()
	{
		"textextract 2\n",
		"textextract\t2\n",
		"  textextract \t 2  \n",
		"textextract 2 # the format version\n",
		"# a note\n\n   # another note\ntextextract 2\n",
		"\n\n\ttextextract 2\n",
	};

	/// <summary>Template texts that start with the version 3 header, written with the same whitespace and comments as the version 1 header.</summary>
	public static TheoryData<string> AcceptedVersion3TemplateHeaders => new()
	{
		"textextract 3\n",
		"textextract\t3\n",
		"  textextract \t 3  \n",
		"textextract 3 # the format version\n",
		"# a note\n\n   # another note\ntextextract 3\n",
		"\n\n\ttextextract 3\n",
	};

	/// <summary>Catalog texts that start with the version 1 header, each followed by one entry.</summary>
	public static TheoryData<string> AcceptedCatalogHeaders => new()
	{
		"catalog 1\n",
		"catalog\t1\n",
		"  catalog \t 1  \n",
		"catalog 1 # the format version\n",
		"# a note\n\n   # another note\ncatalog 1\n",
		"\n\n\tcatalog 1\n",
	};

	/// <summary>Template texts without a version 1 header, the diagnostics the engine reports in order, and the position of the TX0002 among them.</summary>
	public static TheoryData<string, string> TemplatesWithoutTheHeader => new()
	{
		{ TEMPLATE_BODY, "TX0002 1:1" },
		{ "# note\n\n  " + TEMPLATE_BODY, "TX0002 3:3" },
		{ "field OK `y`\ntextextract 1\nstate S\n  match `{{OK}}`\n", "TX0002 1:1" },
		{ string.Empty, "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
		{ "# a template that holds nothing but a comment\n", "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
		{ "Textextract 1\n" + TEMPLATE_BODY, "TX0002 1:1|TX0011 1:1" },
		{ "TEXTEXTRACT 1\n" + TEMPLATE_BODY, "TX0002 1:1|TX0011 1:1" },
		{ "textextract1\n" + TEMPLATE_BODY, "TX0002 1:1|TX0011 1:1" },
		{ "catalog 1\n" + TEMPLATE_BODY, "TX0002 1:1|TX0011 1:1" },
		{ "textextract = 1\n" + TEMPLATE_BODY, "TX0004 1:13|TX0002 2:1" },
	};

	/// <summary>Catalog texts without a version 1 header, and the diagnostics the engine reports in order.</summary>
	public static TheoryData<string, string> CatalogsWithoutTheHeader => new()
	{
		{ CATALOG_BODY, "TX2010 1:1" },
		{ "# note\n\n  " + CATALOG_BODY, "TX2010 3:3" },
		{ "entry `p` `c` uses t\ncatalog 1\n", "TX2010 1:1" },
		{ string.Empty, "TX2010 1:1" },
		{ "# a catalog that holds nothing but a comment\n", "TX2010 1:1" },
		{ "Catalog 1\n" + CATALOG_BODY, "TX0011 1:1|TX2010 1:1" },
		{ "catalog1\n" + CATALOG_BODY, "TX0011 1:1|TX2010 1:1" },
		{ "textextract 1\n" + CATALOG_BODY, "TX0011 1:1|TX2010 1:1" },
	};

	/// <summary>The words that the last row of section 2.3.8 of the TextExtract specification reserves for later versions and for the catalog language.</summary>
	public static TheoryData<string> ReservedForLaterVersions => new()
	{
		"type", "as", "include", "default", "import", "catalog", "entry", "uses",
	};

	/// <summary>The codes of the four messages and the names that <see cref="DiagnosticCodes.GetName(string)"/> returns for them.</summary>
	public static TheoryData<string, string> HeaderCodeNames => new()
	{
		{ "TX0002", "MissingHeader" },
		{ "TX0003", "UnsupportedVersion" },
		{ "TX2010", "CatalogMissingHeader" },
		{ "TX2011", "CatalogUnsupportedVersion" },
	};

	private static string UnsupportedVersionMessage(string shown) => "Format version '" + shown + "' is not supported; this engine reads versions 1 to 3.";

	private static string CatalogUnsupportedVersionMessage(string shown) => "Catalog format version '" + shown + "' is not supported; this engine reads version 1.";
}
