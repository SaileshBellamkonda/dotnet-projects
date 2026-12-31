// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Diagnostics;

/// <summary>
/// Holds the code of every Lode diagnostic.
/// </summary>
/// <remarks>
/// <para>
/// A code keeps its meaning and is never reused. The first two digits of the number give its group.
/// </para>
/// </remarks>
public static class DiagnosticCodes
{
	/// <summary>Error: invalid UTF-8.</summary>
	public const string GBLD0001 = "GBLD0001";

	/// <summary>Error: byte order mark is not allowed.</summary>
	public const string GBLD0002 = "GBLD0002";

	/// <summary>Error: noncharacter &lt;code point&gt;.</summary>
	public const string GBLD0003 = "GBLD0003";

	/// <summary>Error: control character &lt;code point&gt; is not allowed.</summary>
	public const string GBLD0004 = "GBLD0004";

	/// <summary>Error: carriage return without line feed.</summary>
	public const string GBLD0005 = "GBLD0005";

	/// <summary>Error: document is larger than &lt;limit&gt; bytes.</summary>
	public const string GBLD0010 = "GBLD0010";

	/// <summary>Error: nesting is deeper than &lt;limit&gt;.</summary>
	public const string GBLD0011 = "GBLD0011";

	/// <summary>Error: more than &lt;limit&gt; values.</summary>
	public const string GBLD0012 = "GBLD0012";

	/// <summary>Error: string or bytes value is longer than &lt;limit&gt; bytes.</summary>
	public const string GBLD0013 = "GBLD0013";

	/// <summary>Error: key, label or tag name is longer than &lt;limit&gt; bytes.</summary>
	public const string GBLD0014 = "GBLD0014";

	/// <summary>Error: number or duration is longer than &lt;limit&gt; characters.</summary>
	public const string GBLD0015 = "GBLD0015";

	/// <summary>Error: evaluation took more than &lt;limit&gt; steps.</summary>
	public const string GBLD0016 = "GBLD0016";

	/// <summary>Error: more than &lt;limit&gt; imports.</summary>
	public const string GBLD0017 = "GBLD0017";

	/// <summary>Error: imports are nested deeper than &lt;limit&gt;.</summary>
	public const string GBLD0018 = "GBLD0018";

	/// <summary>Error: inputs are larger than &lt;limit&gt; bytes together.</summary>
	public const string GBLD0019 = "GBLD0019";

	/// <summary>Error: expression or type has more than &lt;limit&gt; operators.</summary>
	public const string GBLD0020 = "GBLD0020";

	/// <summary>Error: evaluation creates more than &lt;limit&gt; bytes of strings.</summary>
	public const string GBLD0021 = "GBLD0021";

	/// <summary>Error: pattern is longer than &lt;limit&gt; bytes.</summary>
	public const string GBLD0022 = "GBLD0022";

	/// <summary>Error: validation took more than &lt;limit&gt; steps.</summary>
	public const string GBLD0023 = "GBLD0023";

	/// <summary>Warning: more than &lt;limit&gt; diagnostics; the rest are dropped.</summary>
	public const string GBLD0024 = "GBLD0024";

	/// <summary>Error: resolving took longer than &lt;limit&gt;.</summary>
	public const string GBLD0025 = "GBLD0025";

	/// <summary>Error: pattern size is larger than &lt;limit&gt;.</summary>
	public const string GBLD0026 = "GBLD0026";

	/// <summary>Error: more than &lt;limit&gt; patterns.</summary>
	public const string GBLD0027 = "GBLD0027";

	/// <summary>Error: evaluation is nested deeper than &lt;limit&gt;.</summary>
	public const string GBLD0028 = "GBLD0028";

	/// <summary>Error: host functions took longer than &lt;limit&gt;.</summary>
	public const string GBLD0029 = "GBLD0029";

	/// <summary>Error: unexpected character &lt;character&gt;.</summary>
	public const string GBLD0101 = "GBLD0101";

	/// <summary>Error: string is not terminated.</summary>
	public const string GBLD0102 = "GBLD0102";

	/// <summary>Error: tab in a quoted string.</summary>
	public const string GBLD0103 = "GBLD0103";

	/// <summary>Error: invalid escape &lt;escape&gt;.</summary>
	public const string GBLD0104 = "GBLD0104";

	/// <summary>Error: escape yields an unpaired surrogate or a noncharacter.</summary>
	public const string GBLD0105 = "GBLD0105";

	/// <summary>Error: raw string is not terminated.</summary>
	public const string GBLD0106 = "GBLD0106";

	/// <summary>Error: block comment is not terminated.</summary>
	public const string GBLD0107 = "GBLD0107";

	/// <summary>Error: three quotes must be followed by a line ending.</summary>
	public const string GBLD0108 = "GBLD0108";

	/// <summary>Error: line does not start with the margin.</summary>
	public const string GBLD0109 = "GBLD0109";

	/// <summary>Error: multi-line string is not terminated.</summary>
	public const string GBLD0110 = "GBLD0110";

	/// <summary>Error: three quotes after other text does not close the string.</summary>
	public const string GBLD0111 = "GBLD0111";

	/// <summary>Error: invalid number.</summary>
	public const string GBLD0112 = "GBLD0112";

	/// <summary>Error: invalid duration.</summary>
	public const string GBLD0113 = "GBLD0113";

	/// <summary>Error: duration is not a whole number of 100 nanosecond ticks.</summary>
	public const string GBLD0114 = "GBLD0114";

	/// <summary>Error: invalid date, time or timestamp form.</summary>
	public const string GBLD0115 = "GBLD0115";

	/// <summary>Error: date or time does not exist.</summary>
	public const string GBLD0116 = "GBLD0116";

	/// <summary>Error: invalid base64.</summary>
	public const string GBLD0117 = "GBLD0117";

	/// <summary>Error: invalid hexadecimal bytes.</summary>
	public const string GBLD0118 = "GBLD0118";

	/// <summary>Error: expected &lt;expected&gt;.</summary>
	public const string GBLD0201 = "GBLD0201";

	/// <summary>Error: unexpected end of input, expected &lt;expected&gt;.</summary>
	public const string GBLD0202 = "GBLD0202";

	/// <summary>Error: missing separator.</summary>
	public const string GBLD0203 = "GBLD0203";

	/// <summary>Error: empty entry or element.</summary>
	public const string GBLD0204 = "GBLD0204";

	/// <summary>Error: whitespace is not allowed around . in a key.</summary>
	public const string GBLD0205 = "GBLD0205";

	/// <summary>Error: raw and multi-line strings cannot be keys or labels.</summary>
	public const string GBLD0206 = "GBLD0206";

	/// <summary>Error: a tag takes at most one payload.</summary>
	public const string GBLD0207 = "GBLD0207";

	/// <summary>Error: binary - needs whitespace, a line ending or a comment on each side.</summary>
	public const string GBLD0208 = "GBLD0208";

	/// <summary>Error: unknown directive &lt;name&gt;.</summary>
	public const string GBLD0220 = "GBLD0220";

	/// <summary>Error: directive &lt;name&gt; appears twice.</summary>
	public const string GBLD0221 = "GBLD0221";

	/// <summary>Error: directive after the first entry.</summary>
	public const string GBLD0222 = "GBLD0222";

	/// <summary>Error: %lode must be the first directive.</summary>
	public const string GBLD0223 = "GBLD0223";

	/// <summary>Error: invalid argument of &lt;name&gt;.</summary>
	public const string GBLD0224 = "GBLD0224";

	/// <summary>Error: version &lt;version&gt; is newer than the reader's &lt;version&gt;.</summary>
	public const string GBLD0225 = "GBLD0225";

	/// <summary>Error: version &lt;version&gt; has another major version.</summary>
	public const string GBLD0226 = "GBLD0226";

	/// <summary>Error: &lt;construct&gt; is not allowed in the data profile.</summary>
	public const string GBLD0301 = "GBLD0301";

	/// <summary>Error: duplicate key &lt;key&gt;.</summary>
	public const string GBLD0302 = "GBLD0302";

	/// <summary>Error: @&lt;tag&gt; takes one string argument.</summary>
	public const string GBLD0303 = "GBLD0303";

	/// <summary>Error: invalid argument of @&lt;tag&gt;.</summary>
	public const string GBLD0304 = "GBLD0304";

	/// <summary>Error: unknown tag @&lt;tag&gt;.</summary>
	public const string GBLD0305 = "GBLD0305";

	/// <summary>Error: tag @&lt;tag&gt; is not registered for &lt;type&gt;.</summary>
	public const string GBLD0306 = "GBLD0306";

	/// <summary>Error: &lt;type&gt; needs a tag.</summary>
	public const string GBLD0307 = "GBLD0307";

	/// <summary>Error: value does not fit &lt;type&gt;.</summary>
	public const string GBLD0308 = "GBLD0308";

	/// <summary>Error: invalid JSON: &lt;reason&gt;.</summary>
	public const string GBLD0309 = "GBLD0309";

	/// <summary>Error: string cannot be written: &lt;code point&gt;.</summary>
	public const string GBLD0310 = "GBLD0310";

	/// <summary>Error: unknown name &lt;name&gt;.</summary>
	public const string GBLD0401 = "GBLD0401";

	/// <summary>Error: reference cycle: &lt;names&gt;.</summary>
	public const string GBLD0402 = "GBLD0402";

	/// <summary>Error: operator &lt;operator&gt; does not apply to &lt;kinds&gt;.</summary>
	public const string GBLD0403 = "GBLD0403";

	/// <summary>Error: unknown function &lt;name&gt;.</summary>
	public const string GBLD0404 = "GBLD0404";

	/// <summary>Error: function &lt;name&gt; is not allowed by this program.</summary>
	public const string GBLD0405 = "GBLD0405";

	/// <summary>Error: invalid arguments of &lt;name&gt;.</summary>
	public const string GBLD0406 = "GBLD0406";

	/// <summary>Error: arithmetic error: &lt;reason&gt;.</summary>
	public const string GBLD0407 = "GBLD0407";

	/// <summary>Error: no member or element &lt;name&gt;.</summary>
	public const string GBLD0408 = "GBLD0408";

	/// <summary>Error: ... does not apply to &lt;kind&gt;.</summary>
	public const string GBLD0409 = "GBLD0409";

	/// <summary>Error: import &lt;reference&gt; cannot be resolved.</summary>
	public const string GBLD0410 = "GBLD0410";

	/// <summary>Error: import cycle: &lt;references&gt;.</summary>
	public const string GBLD0411 = "GBLD0411";

	/// <summary>Error: invalid pattern &lt;pattern&gt;.</summary>
	public const string GBLD0412 = "GBLD0412";

	/// <summary>Error: import &lt;reference&gt; is blocked by policy.</summary>
	public const string GBLD0413 = "GBLD0413";

	/// <summary>Error: name &lt;name&gt; is declared twice.</summary>
	public const string GBLD0414 = "GBLD0414";

	/// <summary>Error: function &lt;name&gt; failed or returned an invalid value.</summary>
	public const string GBLD0415 = "GBLD0415";

	/// <summary>Error: expected &lt;type&gt;, found &lt;kind&gt;.</summary>
	public const string GBLD0501 = "GBLD0501";

	/// <summary>Error: &lt;value&gt; is outside &lt;range&gt;.</summary>
	public const string GBLD0502 = "GBLD0502";

	/// <summary>Error: &lt;value&gt; does not match &lt;pattern&gt;.</summary>
	public const string GBLD0503 = "GBLD0503";

	/// <summary>Error: length &lt;length&gt; is outside &lt;range&gt;.</summary>
	public const string GBLD0504 = "GBLD0504";

	/// <summary>Error: field &lt;name&gt; is required.</summary>
	public const string GBLD0505 = "GBLD0505";

	/// <summary>Error: unknown field &lt;name&gt;.</summary>
	public const string GBLD0506 = "GBLD0506";

	/// <summary>Error: rule failed: &lt;rule&gt;.</summary>
	public const string GBLD0507 = "GBLD0507";

	/// <summary>Error: value matches none of &lt;alternatives&gt;.</summary>
	public const string GBLD0508 = "GBLD0508";

	/// <summary>Error: tag @&lt;tag&gt; is not one of &lt;tags&gt;.</summary>
	public const string GBLD0509 = "GBLD0509";

	/// <summary>Error: type &lt;name&gt; is not found.</summary>
	public const string GBLD0510 = "GBLD0510";

	/// <summary>Error: schema &lt;reference&gt; cannot be resolved.</summary>
	public const string GBLD0511 = "GBLD0511";

	/// <summary>Error: schema &lt;reference&gt; is blocked by policy.</summary>
	public const string GBLD0512 = "GBLD0512";

	/// <summary>Error: schema content does not match its sha256 pin.</summary>
	public const string GBLD0513 = "GBLD0513";

	/// <summary>Error: schema is larger than &lt;limit&gt; bytes.</summary>
	public const string GBLD0514 = "GBLD0514";

	/// <summary>Warning: %schema is ignored here.</summary>
	public const string GBLD0515 = "GBLD0515";

	/// <summary>Error: type &lt;name&gt; refers to itself without passing through data.</summary>
	public const string GBLD0516 = "GBLD0516";

	/// <summary>Error: range &lt;range&gt; is empty.</summary>
	public const string GBLD0517 = "GBLD0517";

	/// <summary>Error: invalid type term: &lt;reason&gt;.</summary>
	public const string GBLD0518 = "GBLD0518";

	/// <summary>Error: default of &lt;name&gt; completes itself without end.</summary>
	public const string GBLD0519 = "GBLD0519";

	/// <summary>Error: &lt;value&gt; must not equal &lt;literal&gt;.</summary>
	public const string GBLD0520 = "GBLD0520";

	/// <summary>Warning: bidirectional control character &lt;code point&gt;.</summary>
	public const string GBLD0601 = "GBLD0601";

	/// <summary>Warning: version &lt;version&gt; is newer than the reader's; parsed leniently.</summary>
	public const string GBLD0602 = "GBLD0602";

	/// <summary>Error: type &lt;type&gt; is not supported.</summary>
	public const string GBLD0701 = "GBLD0701";

	/// <summary>Error: invalid registry: &lt;reason&gt;.</summary>
	public const string GBLD0702 = "GBLD0702";

	/// <summary>Error: registry file &lt;path&gt; is missing, out of date or not needed.</summary>
	public const string GBLD0703 = "GBLD0703";
}
