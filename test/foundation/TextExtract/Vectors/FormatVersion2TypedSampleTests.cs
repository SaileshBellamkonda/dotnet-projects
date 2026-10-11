// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// The tables of valid and invalid texts of every type of section 5.1 of the TextExtract specification (vector D.42 of Appendix D, sections Y.int to Y.bytes). Each text is captured by a field declared
/// <c>as TYPE</c>: a valid text gets the typed value and the canonical text of the table, an invalid text stays a text and is reported once (TX1101), or fails
/// the extraction under <c>StrictTypes</c> (TX1102). The captured text is never trimmed, so a leading or trailing space makes a text invalid.
/// </summary>
[Trait("Spec", "FormatVersion2")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class FormatVersion2TypedSampleTests
{
	/// <summary>The valid samples: the type word, the captured text and the canonical text.</summary>
	public static TheoryData<string, string, string> ValidSamples => new()
	{
		{ "int", "0", "0" },
		{ "int", "7", "7" },
		{ "int", "-12", "-12" },
		{ "int", "007", "7" },
		{ "int", "+5", "5" },
		{ "int", "-0", "0" },
		{ "int", "+0", "0" },
		{ "int", "-007", "-7" },
		{ "int", "9223372036854775807", "9223372036854775807" },
		{ "int", "-9223372036854775808", "-9223372036854775808" },
		{ "uint", "0", "0" },
		{ "uint", "4294967297", "4294967297" },
		{ "uint", "007", "7" },
		{ "uint", "00", "0" },
		{ "uint", "18446744073709551615", "18446744073709551615" },
		{ "bool", "true", "true" },
		{ "bool", "TRUE", "true" },
		{ "bool", "True", "true" },
		{ "bool", "tRuE", "true" },
		{ "bool", "yes", "true" },
		{ "bool", "Yes", "true" },
		{ "bool", "on", "true" },
		{ "bool", "ON", "true" },
		{ "bool", "enabled", "true" },
		{ "bool", "Enabled", "true" },
		{ "bool", "false", "false" },
		{ "bool", "False", "false" },
		{ "bool", "FALSE", "false" },
		{ "bool", "no", "false" },
		{ "bool", "NO", "false" },
		{ "bool", "off", "false" },
		{ "bool", "Off", "false" },
		{ "bool", "disabled", "false" },
		{ "bool", "DISABLED", "false" },
		{ "ipv4", "192.0.2.1", "192.0.2.1" },
		{ "ipv4", "0.0.0.0", "0.0.0.0" },
		{ "ipv4", "255.255.255.255", "255.255.255.255" },
		{ "ipv4", "10.0.0.10", "10.0.0.10" },
		{ "ipv4", "1.2.3.4", "1.2.3.4" },
		{ "ipv6", "2001:db8::1", "2001:db8::1" },
		{ "ipv6", "2001:0DB8:0000:0000:0000:0000:0000:0001", "2001:db8::1" },
		{ "ipv6", "::", "::" },
		{ "ipv6", "::1", "::1" },
		{ "ipv6", "fe80::1", "fe80::1" },
		{ "ipv6", "FE80::1", "fe80::1" },
		{ "ipv6", "1:2:3:4:5:6:7:8", "1:2:3:4:5:6:7:8" },
		{ "ipv6", "2001:db8:0:0:1:0:0:1", "2001:db8::1:0:0:1" },
		{ "ipv6", "1:0:0:2:0:0:0:3", "1:0:0:2::3" },
		{ "ipv6", "1:0:2:0:3:0:4:0", "1:0:2:0:3:0:4:0" },
		{ "ipv6", "2001:db8::", "2001:db8::" },
		{ "ipv6", "0:0:0:0:0:0:0:0", "::" },
		{ "ipv6", "1:0:0:0:0:0:0:0", "1::" },
		{ "ipv6", "1:2:3:4:5:6:7::", "1:2:3:4:5:6:7:0" },
		{ "ipv6", "1::3:4:5:6:7:8", "1:0:3:4:5:6:7:8" },
		{ "ipv6", "::ffff:192.0.2.1", "::ffff:192.0.2.1" },
		{ "ipv6", "::FFFF:C000:201", "::ffff:192.0.2.1" },
		{ "ipv6", "64:ff9b::192.0.2.33", "64:ff9b::c000:221" },
		{ "mac", "aa:bb:cc:dd:ee:ff", "aa:bb:cc:dd:ee:ff" },
		{ "mac", "AA-BB-CC-DD-EE-FF", "aa:bb:cc:dd:ee:ff" },
		{ "mac", "aabb.ccdd.eeff", "aa:bb:cc:dd:ee:ff" },
		{ "mac", "AABB.CCDD.EEFF", "aa:bb:cc:dd:ee:ff" },
		{ "mac", "00:1A:2b:3C:4d:5E", "00:1a:2b:3c:4d:5e" },
		{ "duration", "00:12:44", "00:12:44" },
		{ "duration", "0:00:01", "00:00:01" },
		{ "duration", "00:00:00", "00:00:00" },
		{ "duration", "1:05:00", "01:05:00" },
		{ "duration", "100:00:00", "4.04:00:00" },
		{ "duration", "1w2d", "9.00:00:00" },
		{ "duration", "1w", "7.00:00:00" },
		{ "duration", "3d04h", "3.04:00:00" },
		{ "duration", "1h30m", "01:30:00" },
		{ "duration", "5m30s", "00:05:30" },
		{ "duration", "90s", "00:01:30" },
		{ "duration", "0s", "00:00:00" },
		{ "duration", "250ms", "00:00:00.2500000" },
		{ "duration", "1m30s500ms", "00:01:30.5000000" },
		{ "duration", "5m5ms", "00:05:00.0050000" },
		{ "bytes", "0", "0" },
		{ "bytes", "512", "512" },
		{ "bytes", "1500", "1500" },
		{ "bytes", "007", "7" },
		{ "bytes", "512B", "512" },
		{ "bytes", "0 B", "0" },
		{ "bytes", "10K", "10240" },
		{ "bytes", "10 KB", "10240" },
		{ "bytes", "10KiB", "10240" },
		{ "bytes", "2M", "2097152" },
		{ "bytes", "2 MiB", "2097152" },
		{ "bytes", "1G", "1073741824" },
		{ "bytes", "1GiB", "1073741824" },
		{ "bytes", "1TB", "1099511627776" },
		{ "bytes", "18446744073709551615", "18446744073709551615" },
		{ "bytes", "16777215T", "18446742974197923840" },
	};

	/// <summary>The invalid samples: the type word and the captured text.</summary>
	public static TheoryData<string, string> InvalidSamples => new()
	{
		{ "int", "9223372036854775808" },
		{ "int", "-9223372036854775809" },
		{ "int", "1,234" },
		{ "int", "1.50" },
		{ "int", "1e3" },
		{ "int", "0x1F" },
		{ "int", "--1" },
		{ "int", "+-1" },
		{ "int", "+" },
		{ "int", "-" },
		{ "int", "NaN" },
		{ "int", "true" },
		{ "int", " 5" },
		{ "int", "5 " },
		{ "int", "5_0" },
		{ "uint", "-1" },
		{ "uint", "+1" },
		{ "uint", "18446744073709551616" },
		{ "uint", "1.0" },
		{ "uint", "1,000" },
		{ "uint", " 1" },
		{ "uint", "1 " },
		{ "uint", "0x10" },
		{ "bool", "1" },
		{ "bool", "0" },
		{ "bool", "t" },
		{ "bool", "y" },
		{ "bool", "n" },
		{ "bool", "up" },
		{ "bool", "down" },
		{ "bool", "null" },
		{ "bool", "truee" },
		{ "bool", " true" },
		{ "bool", "true " },
		{ "bool", "enable" },
		{ "bool", "disable" },
		{ "ipv4", "192.0.2" },
		{ "ipv4", "1.2.3" },
		{ "ipv4", "1.2.3." },
		{ "ipv4", "1.2.3.4.5" },
		{ "ipv4", "256.0.0.1" },
		{ "ipv4", "01.2.3.4" },
		{ "ipv4", "192.0.2.01" },
		{ "ipv4", "1.2.3.00" },
		{ "ipv4", "::1" },
		{ "ipv4", " 1.2.3.4" },
		{ "ipv4", "1.2.3.4 " },
		{ "ipv4", "1..3.4" },
		{ "ipv4", "1.2.3.-4" },
		{ "ipv4", "a.b.c.d" },
		{ "ipv4", "1.2.3.4/24" },
		{ "ipv4", "1.2.3.+4" },
		{ "ipv4", "0x1.2.3.4" },
		{ "ipv6", "2001:db8::1::2" },
		{ "ipv6", "2001:db8:::1" },
		{ "ipv6", "fe80::1%eth0" },
		{ "ipv6", "2001:db8::/32" },
		{ "ipv6", "12345::1" },
		{ "ipv6", "g::1" },
		{ "ipv6", "1:2:3:4:5:6:7" },
		{ "ipv6", "1:2:3:4:5:6:7:8:9" },
		{ "ipv6", ":1:2:3:4:5:6:7" },
		{ "ipv6", "1:2:3:4:5:6:7:" },
		{ "ipv6", ":1" },
		{ "ipv6", "1:" },
		{ "ipv6", "::1.2.3" },
		{ "ipv6", "::ffff:192.0.2.01" },
		{ "ipv6", " ::1" },
		{ "ipv6", "::1 " },
		{ "ipv6", "1:2:3:4:5:6:7:8::" },
		{ "mac", "aa:bb:cc:dd:ee" },
		{ "mac", "aa:bb-cc:dd-ee:ff" },
		{ "mac", "aabbccddeeff" },
		{ "mac", "aa:bb:cc:dd:ee:fg" },
		{ "mac", "a:b:c:d:e:f" },
		{ "mac", "aabb.ccdd" },
		{ "mac", "aa:bb:cc:dd:ee:ff:00" },
		{ "mac", "aa.bb.cc.dd.ee.ff" },
		{ "mac", "aabb:ccdd:eeff" },
		{ "mac", " aa:bb:cc:dd:ee:ff" },
		{ "duration", "12:44" },
		{ "duration", "1:5:00" },
		{ "duration", "01:2:03" },
		{ "duration", "0:60:00" },
		{ "duration", "0:00:60" },
		{ "duration", "1:00:00:00" },
		{ "duration", "1d2w" },
		{ "duration", "1d1d" },
		{ "duration", "2m1h" },
		{ "duration", "5 m" },
		{ "duration", "1 h" },
		{ "duration", "-1h" },
		{ "duration", "1.5h" },
		{ "duration", "1h30" },
		{ "duration", "ms" },
		{ "duration", "d" },
		{ "duration", "1H" },
		{ "duration", "9999999999:00:00" },
		{ "duration", "99999999999d" },
		{ "bytes", "1.5G" },
		{ "bytes", "10k" },
		{ "bytes", "10 kb" },
		{ "bytes", "10 PB" },
		{ "bytes", "K" },
		{ "bytes", "-1" },
		{ "bytes", "+1" },
		{ "bytes", "10  K" },
		{ "bytes", "10 K B" },
		{ "bytes", "1,024" },
		{ "bytes", "18446744073709551616" },
		{ "bytes", "16777216T" },
		{ "bytes", "18014398509481984T" },
		{ "bytes", " 10" },
		{ "bytes", "10 " },
	};

	private static string TemplateOf(string type)
	{
		return "textextract 2\n\nfield V `.*` as " + type + "\n\nstate Start\n\tmatch `v:{{V}}` then emit\n";
	}

	private static FieldType ExpectedType(string type)
	{
		return type switch
		{
			"int" => FieldType.Int,
			"uint" => FieldType.UInt,
			"bool" => FieldType.Bool,
			"ipv4" => FieldType.IPv4,
			"ipv6" => FieldType.IPv6,
			"mac" => FieldType.Mac,
			"duration" => FieldType.Duration,
			"bytes" => FieldType.Bytes,
			_ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a type of section 5.1."),
		};
	}

	/// <summary>A valid text keeps its captured text, gets the type and the canonical text of the table, and the typed value of the matching .NET type; no diagnostic is reported.</summary>
	/// <param name="type">The word after <c>as</c>.</param>
	/// <param name="text">The captured text.</param>
	/// <param name="canonical">The canonical text.</param>
	[Theory]
	[MemberData(nameof(ValidSamples))]
	public void Extract_D42_ValidSample_GetsTheTypedValueAndTheCanonicalText(string type, string text, string canonical)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(canonical);
		TextExtractTemplate template = Compile(TemplateOf(type));

		// Act
		ExtractResult lenient = template.Extract("v:" + text + "\n");
		ExtractResult strict = template.Extract("v:" + text + "\n", ExtractOptions.Default with { StrictTypes = true });

		// Assert
		ExtractResult[] results = [lenient, strict];
		foreach (ExtractResult result in results)
		{
			Assert.True(result.Succeeded);
			Assert.Empty(result.Diagnostics);
			FieldValue cell = Assert.Single(result.Records)["V"];
			Assert.Equal(text, cell.Text);
			Assert.Equal(ExpectedType(type), cell.Type);
			Assert.Equal(canonical, cell.Canonical);
			AssertValue(type, canonical, cell);
		}
	}

	/// <summary>An invalid text stays a text with no typed value, and one warning reports it; the same text fails the extraction under <c>StrictTypes</c>.</summary>
	/// <param name="type">The word after <c>as</c>.</param>
	/// <param name="text">The captured text.</param>
	[Theory]
	[MemberData(nameof(InvalidSamples))]
	public void Extract_D42_InvalidSample_StaysATextAndIsReportedOnce(string type, string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);
		ArgumentNullException.ThrowIfNull(text);
		TextExtractTemplate template = Compile(TemplateOf(type));

		// Act
		ExtractResult lenient = template.Extract("v:" + text + "\n");
		ExtractResult strict = template.Extract("v:" + text + "\n", ExtractOptions.Default with { StrictTypes = true });

		// Assert
		Assert.True(lenient.Succeeded);
		FieldValue cell = Assert.Single(lenient.Records)["V"];
		Assert.Equal(text, cell.Text);
		Assert.Equal(FieldType.Text, cell.Type);
		Assert.Equal(text, cell.Canonical);
		AssertNoTypedValue(cell);
		Diagnostic warning = Assert.Single(lenient.Diagnostics);
		Assert.Equal("TX1101 0:0", Position(warning));
		Assert.Equal("Field 'V' has 1 values that are not a valid " + type + "; they stay texts, the first in record 1.", warning.Message);
		AssertFailure(template, strict, "TX1102", 0, "Record 1 holds a value that is not a valid " + type + " for field 'V'.");
	}

	private static void AssertValue(string type, string canonical, FieldValue cell)
	{
		switch (type)
		{
			case "int":
				Assert.True(cell.TryGetInt64(out long signed));
				Assert.Equal(long.Parse(canonical, CultureInfo.InvariantCulture), signed);
				break;
			case "uint":
			case "bytes":
				Assert.True(cell.TryGetUInt64(out ulong unsigned));
				Assert.Equal(ulong.Parse(canonical, CultureInfo.InvariantCulture), unsigned);
				break;
			case "bool":
				Assert.True(cell.TryGetBoolean(out bool flag));
				Assert.Equal(canonical == "true", flag);
				break;
			case "duration":
				Assert.True(cell.TryGetTimeSpan(out TimeSpan span));
				Assert.Equal(TimeSpan.ParseExact(canonical, "c", CultureInfo.InvariantCulture), span);
				break;
			case "ipv4":
			case "ipv6":
				Assert.True(cell.TryGetAddress(out System.Net.IPAddress? address));
				Assert.Equal(System.Net.IPAddress.Parse(canonical), address);
				break;
			default:
				AssertNoTypedValue(cell);
				break;
		}
	}

	private static void AssertNoTypedValue(FieldValue cell)
	{
		Assert.False(cell.TryGetInt64(out _));
		Assert.False(cell.TryGetUInt64(out _));
		Assert.False(cell.TryGetBoolean(out _));
		Assert.False(cell.TryGetTimeSpan(out _));
		Assert.False(cell.TryGetAddress(out _));
	}
}
