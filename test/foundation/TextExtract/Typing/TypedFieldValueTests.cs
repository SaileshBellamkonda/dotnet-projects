// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the typed face of <see cref="FieldValue"/> and <see cref="ExtractRecord"/> (section 8.3 of the TextExtract specification): the type, the canonical text and the
/// accessors of a typed cell, the cells that have none, and the promise that typing never changes equality, hash codes or the size of a value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class TypedFieldValueTests
{
	private const string TEMPLATE =
		"""
		textextract 2

		field N   `\S+`  as int
		field U   `\S+`  as uint
		field B   `\S+`  as bool
		field A4  `\S+`  as ipv4
		field A6  `\S+`  as ipv6
		field M   `\S+`  as mac
		field D   `\S+`  as duration
		field S   `\S+`  as bytes
		field T   `\S+`
		field L   `\S+`  collect

		state Start
			match `{{N}} {{U}} {{B}} {{A4}} {{A6}} {{M}} {{D}} {{S}} {{T}} {{L}}` then emit
		""";

	private const string LINE = "-007 018446744073709551615 Yes 192.0.2.1 2001:DB8::1 AABB.CCDD.EEFF 1w2d 10KiB 007 item";

	private static ExtractRecord Record()
	{
		ExtractResult result = Compile(TEMPLATE).Extract(LINE);
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		return Assert.Single(result.Records);
	}

	/// <summary>The size of the value did not grow: a record row holds one reference per cell, typed or not.</summary>
	[Fact]
	public void FieldValue_Size_IsOneReference()
	{
		// Arrange & Act
		int size = Unsafe.SizeOf<FieldValue>();

		// Assert
		Assert.Equal(IntPtr.Size, size);
	}

	/// <summary>A typed cell keeps the captured text, and shows its type and its canonical text.</summary>
	[Fact]
	public void TypedCells_ShowTheTextTheTypeAndTheCanonicalText()
	{
		// Arrange
		ExtractRecord record = Record();

		// Act & Assert
		Assert.Equal(("-007", FieldType.Int, "-7"), (record["N"].Text, record["N"].Type, record["N"].Canonical));
		Assert.Equal(("018446744073709551615", FieldType.UInt, "18446744073709551615"), (record["U"].Text, record["U"].Type, record["U"].Canonical));
		Assert.Equal(("Yes", FieldType.Bool, "true"), (record["B"].Text, record["B"].Type, record["B"].Canonical));
		Assert.Equal(("192.0.2.1", FieldType.IPv4, "192.0.2.1"), (record["A4"].Text, record["A4"].Type, record["A4"].Canonical));
		Assert.Equal(("2001:DB8::1", FieldType.IPv6, "2001:db8::1"), (record["A6"].Text, record["A6"].Type, record["A6"].Canonical));
		Assert.Equal(("AABB.CCDD.EEFF", FieldType.Mac, "aa:bb:cc:dd:ee:ff"), (record["M"].Text, record["M"].Type, record["M"].Canonical));
		Assert.Equal(("1w2d", FieldType.Duration, "9.00:00:00"), (record["D"].Text, record["D"].Type, record["D"].Canonical));
		Assert.Equal(("10KiB", FieldType.Bytes, "10240"), (record["S"].Text, record["S"].Type, record["S"].Canonical));
		Assert.Equal(("007", FieldType.Text, "007"), (record["T"].Text, record["T"].Type, record["T"].Canonical));
	}

	/// <summary>A cell answers only the accessors of its own type; every other accessor answers no and leaves the default.</summary>
	[Fact]
	public void Accessors_AnswerOnlyForTheTypeOfTheCell()
	{
		// Arrange
		ExtractRecord record = Record();
		string[] names = ["N", "U", "B", "A4", "A6", "M", "D", "S", "T", "L"];
		string[] expected = ["int", "uint", "bool", "address", "address", "", "span", "uint", "", ""];

		for (int index = 0; index < names.Length; index++)
		{
			// Act
			FieldValue cell = record[names[index]];
			List<string> answers = [];
			if (cell.TryGetInt64(out long signed))
			{
				answers.Add("int");
				Assert.Equal(-7L, signed);
			}
			else
			{
				Assert.Equal(0L, signed);
			}

			if (cell.TryGetUInt64(out ulong unsigned))
			{
				answers.Add("uint");
				Assert.Equal(index == 1 ? ulong.MaxValue : 10240UL, unsigned);
			}
			else
			{
				Assert.Equal(0UL, unsigned);
			}

			if (cell.TryGetBoolean(out bool flag))
			{
				answers.Add("bool");
				Assert.True(flag);
			}
			else
			{
				Assert.False(flag);
			}

			if (cell.TryGetTimeSpan(out TimeSpan span))
			{
				answers.Add("span");
				Assert.Equal(TimeSpan.FromDays(9), span);
			}
			else
			{
				Assert.Equal(TimeSpan.Zero, span);
			}

			if (cell.TryGetAddress(out IPAddress? address))
			{
				answers.Add("address");
				Assert.NotNull(address);
			}
			else
			{
				Assert.Null(address);
			}

			// Assert
			Assert.Equal(expected[index], string.Concat(answers));
		}
	}

	/// <summary>An address cell gives an address of its family; an IPv6 cell gives an IPv6 address also for a mapped IPv4 address, and each call gives a new object.</summary>
	[Fact]
	public void TryGetAddress_AddressCells_GiveTheAddressOfTheirFamily()
	{
		// Arrange
		ExtractRecord record = Record();
		ExtractRecord mapped = Assert.Single(Compile(TEMPLATE).Extract("1 1 on 1.1.1.1 ::ffff:192.0.2.1 aa:bb:cc:dd:ee:ff 1s 1 t l").Records);

		// Act
		bool v4 = record["A4"].TryGetAddress(out IPAddress? four);
		bool again = record["A4"].TryGetAddress(out IPAddress? fourAgain);
		bool v6 = record["A6"].TryGetAddress(out IPAddress? six);
		bool isMapped = mapped["A6"].TryGetAddress(out IPAddress? sixMapped);

		// Assert
		Assert.True(v4);
		Assert.True(again);
		Assert.True(v6);
		Assert.True(isMapped);
		Assert.Equal(AddressFamily.InterNetwork, four!.AddressFamily);
		Assert.Equal(IPAddress.Parse("192.0.2.1"), four);
		Assert.NotSame(four, fourAgain);
		Assert.Equal(AddressFamily.InterNetworkV6, six!.AddressFamily);
		Assert.Equal(IPAddress.Parse("2001:db8::1"), six);
		Assert.Equal(AddressFamily.InterNetworkV6, sixMapped!.AddressFamily);
		Assert.True(sixMapped.IsIPv4MappedToIPv6);
	}

	/// <summary>A list has no type, its canonical text is the empty text, and no accessor answers.</summary>
	[Fact]
	public void List_HasNoTypedForm()
	{
		// Arrange
		FieldValue list = Record()["L"];

		// Act & Assert
		Assert.True(list.IsList);
		Assert.Equal(FieldType.Text, list.Type);
		Assert.Equal(string.Empty, list.Canonical);
		Assert.False(list.TryGetInt64(out _));
		Assert.False(list.TryGetUInt64(out _));
		Assert.False(list.TryGetBoolean(out _));
		Assert.False(list.TryGetTimeSpan(out _));
		Assert.False(list.TryGetAddress(out _));
	}

	/// <summary>The default value is the empty text cell: type text, empty canonical text, and no accessor answers.</summary>
	[Fact]
	public void Default_IsATextCellWithoutATypedForm()
	{
		// Arrange
		FieldValue value = default;

		// Act & Assert
		Assert.Equal(FieldType.Text, value.Type);
		Assert.Equal(string.Empty, value.Canonical);
		Assert.False(value.TryGetInt64(out long signed));
		Assert.False(value.TryGetUInt64(out ulong unsigned));
		Assert.False(value.TryGetBoolean(out bool flag));
		Assert.False(value.TryGetTimeSpan(out TimeSpan span));
		Assert.False(value.TryGetAddress(out IPAddress? address));
		Assert.Equal((0L, 0UL, false, TimeSpan.Zero, null), (signed, unsigned, flag, span, address));
	}

	/// <summary>A cell made by <see cref="FieldValue.FromText"/> is a text cell even when its text is a valid number.</summary>
	[Fact]
	public void FromText_NumberText_IsAPlainTextCell()
	{
		// Arrange & Act
		FieldValue value = FieldValue.FromText("42");

		// Assert
		Assert.Equal(FieldType.Text, value.Type);
		Assert.Equal("42", value.Canonical);
		Assert.False(value.TryGetInt64(out _));
	}

	/// <summary>A typed cell equals a plain text cell with the same text, with the same hash code; two texts that differ do not, although their canonical texts are the same.</summary>
	[Fact]
	public void Equality_ComparesTheTextOnly()
	{
		// Arrange
		FieldValue typed = Record()["N"];
		FieldValue plain = FieldValue.FromText("-007");
		FieldValue sameValueOtherText = FieldValue.FromText("-7");

		// Act & Assert
		Assert.Equal(plain, typed);
		Assert.True(typed == plain);
		Assert.False(typed != plain);
		Assert.Equal(plain.GetHashCode(), typed.GetHashCode());
		Assert.NotEqual(sameValueOtherText, typed);
		Assert.False(typed.Equals((object)sameValueOtherText));
		Assert.True(typed.Equals((object)plain));
		Assert.NotEqual(FieldValue.FromItems(["-007"]), typed);
	}

	/// <summary>A record with typed cells equals a record of the same names and texts with plain cells, and shows the captured texts when printed.</summary>
	[Fact]
	public void ExtractRecord_WithTypedCells_EqualsTheRecordOfPlainCellsAndPrintsTheTexts()
	{
		// Arrange
		TextExtractTemplate typed = Compile("textextract 2\n\nfield N `\\S+` as int\nfield T `\\S+`\n\nstate Start\n\tmatch `{{N}} {{T}}` then emit\n");
		TextExtractTemplate plain = Compile("textextract 1\n\nfield N `\\S+`\nfield T `\\S+`\n\nstate Start\n\tmatch `{{N}} {{T}}` then emit\n");

		// Act
		ExtractRecord withTypes = Assert.Single(typed.Extract("007 x").Records);
		ExtractRecord withoutTypes = Assert.Single(plain.Extract("007 x").Records);

		// Assert
		Assert.Equal(withoutTypes, withTypes);
		Assert.Equal(withoutTypes.GetHashCode(), withTypes.GetHashCode());
		Assert.Equal("{N=\"007\", T=\"x\"}", withTypes.ToString());
		Assert.Equal(FieldType.Int, withTypes["N"].Type);
		Assert.Equal(FieldType.Text, withoutTypes["N"].Type);
	}
}
