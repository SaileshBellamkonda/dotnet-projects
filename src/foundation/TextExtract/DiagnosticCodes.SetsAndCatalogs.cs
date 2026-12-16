// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

public static partial class DiagnosticCodes
{
	/// <summary>
	/// <c>EmptySet</c> (error): A template set needs at least one template.
	/// </summary>
	public const string TX2001 = "TX2001";

	/// <summary>
	/// <c>SetMissingKey</c> (error): Template '&lt;name&gt;' declares no key field, but sets of several templates join their rows on key fields.
	/// </summary>
	public const string TX2002 = "TX2002";

	/// <summary>
	/// <c>SetKeyMismatch</c> (error): Template '&lt;name&gt;' has key fields (&lt;keys&gt;) that differ from those of '&lt;first&gt;' (&lt;firstKeys&gt;).
	/// </summary>
	public const string TX2003 = "TX2003";

	/// <summary>
	/// <c>SetDuplicateColumn</c> (warning): Field '&lt;name&gt;' of template '&lt;template&gt;' is hidden by the field of the same name in an earlier template.
	/// </summary>
	public const string TX2004 = "TX2004";

	/// <summary>
	/// <c>CatalogMissingHeader</c> (error): The first directive must be 'catalog 1'.
	/// </summary>
	public const string TX2010 = "TX2010";

	/// <summary>
	/// <c>CatalogUnsupportedVersion</c> (error): Catalog format version '&lt;version&gt;' is not supported; this engine reads version 1.
	/// </summary>
	public const string TX2011 = "TX2011";

	/// <summary>
	/// <c>MalformedEntry</c> (error): Expected: entry PLATFORM-PATTERN COMMAND-PATTERN uses TEMPLATE[, TEMPLATE ...].
	/// </summary>
	public const string TX2012 = "TX2012";

	/// <summary>
	/// <c>InvalidEntryPattern</c> (error): The &lt;which&gt; pattern cannot be compiled (&lt;reason&gt;).
	/// </summary>
	public const string TX2013 = "TX2013";

	/// <summary>
	/// <c>UnknownTemplate</c> (error): Template '&lt;name&gt;' was not found by the template source.
	/// </summary>
	public const string TX2014 = "TX2014";

	/// <summary>
	/// <c>TemplateFailed</c> (error): Template '&lt;name&gt;' has errors; see the diagnostics with that source.
	/// </summary>
	public const string TX2015 = "TX2015";

	/// <summary>
	/// <c>TooManyEntries</c> (error): More than &lt;limit&gt; entries are declared.
	/// </summary>
	public const string TX2016 = "TX2016";
}
