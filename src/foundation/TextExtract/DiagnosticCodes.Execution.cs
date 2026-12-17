// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

public static partial class DiagnosticCodes
{
	/// <summary>
	/// <c>Aborted</c> (error): Extraction aborted by the rule at template line &lt;ruleLine&gt; in state '&lt;state&gt;'&lt;text&gt;: input line &lt;line&gt; is '&lt;excerpt&gt;'.
	/// </summary>
	public const string TX1001 = "TX1001";

	/// <summary>
	/// <c>InputTooLarge</c> (error): The input exceeds &lt;limit&gt; characters.
	/// </summary>
	public const string TX1002 = "TX1002";

	/// <summary>
	/// <c>LineTooLong</c> (error): Input line &lt;line&gt; has &lt;length&gt; characters; the limit is &lt;limit&gt;. For a line of a
	/// reader, whose length is not reported, &lt;length&gt; reads "more than &lt;limit&gt;".
	/// </summary>
	public const string TX1003 = "TX1003";

	/// <summary>
	/// <c>TooManyRecords</c> (error): More than &lt;limit&gt; records were produced.
	/// </summary>
	public const string TX1004 = "TX1004";

	/// <summary>
	/// <c>MatchTimeout</c> (error): Matching input line &lt;line&gt; against the rule at template line &lt;ruleLine&gt; exceeded &lt;timeout&gt; ms.
	/// </summary>
	public const string TX1005 = "TX1005";

	/// <summary>
	/// <c>NoRuleMatched</c> (warning): &lt;lines&gt; lines were read but no rule matched any of them.
	/// </summary>
	public const string TX1010 = "TX1010";

	/// <summary>
	/// <c>InvalidTypedValue</c> (warning): Field '&lt;name&gt;' has &lt;count&gt; values that are not a valid &lt;type&gt;; they stay texts, the first in record &lt;record&gt;.
	/// </summary>
	public const string TX1101 = "TX1101";

	/// <summary>
	/// <c>TypedValueRejected</c> (error): Record &lt;record&gt; holds a value that is not a valid &lt;type&gt; for field '&lt;name&gt;'.
	/// </summary>
	public const string TX1102 = "TX1102";

	/// <summary>
	/// <c>ExampleRecordCount</c> (warning): Example '&lt;name&gt;' expects &lt;expected&gt; records and the input gives &lt;actual&gt;.
	/// </summary>
	public const string TX1110 = "TX1110";

	/// <summary>
	/// <c>ExampleCellDiffers</c> (warning): Example '&lt;name&gt;': record &lt;n&gt;, field '&lt;field&gt;' expects &lt;expected&gt; and the input gives &lt;actual&gt;.
	/// </summary>
	public const string TX1111 = "TX1111";

	/// <summary>
	/// <c>ExampleRunFailed</c> (warning): Example '&lt;name&gt;': the extraction failed with &lt;code&gt;.
	/// </summary>
	public const string TX1112 = "TX1112";
}
