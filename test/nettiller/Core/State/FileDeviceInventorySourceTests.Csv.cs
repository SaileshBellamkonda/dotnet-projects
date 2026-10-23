// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The CSV half of the tests of <see cref="FileDeviceInventorySource"/>: valid files with quoted fields, empty files, malformed files, headers that are not valid and rows that are not valid.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FileDeviceInventorySourceTests
{
	#region Valid files

	/// <summary>
	/// Verifies that every column is read, that an empty cell is a missing value, and that the order of the file is kept.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_ReadsEveryColumnInFileOrder()
	{
		// Arrange
		_ = Write("fleet.csv", "name,host,port,deviceType,credentialDomain,deviceKey,attributes.site,attributes.rack\r\nedge-1,10.0.0.1,2222,cisco_ios,lab,cmdb-1,ams,12\r\nedge-2,edge-2.example.net,,,,,,\r\n");

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.csv"), Ct);

		// Assert
		Assert.Equal(2, entries.Count);
		Assert.Equal(
			new DeviceInventoryEntry
			{
				Name = "edge-1",
				Host = "10.0.0.1",
				Port = 2222,
				DeviceType = "cisco_ios",
				CredentialDomain = "lab",
				DeviceKey = "cmdb-1",
				Attributes = new Dictionary<string, string> { ["site"] = "ams", ["rack"] = "12" },
			},
			entries[0]);
		Assert.Equal(new DeviceInventoryEntry { Name = "edge-2", Host = "edge-2.example.net" }, entries[1]);
	}

	/// <summary>
	/// Verifies that line breaks may be CRLF, LF or CR, that the last line needs no break, that blank lines are skipped, and that a column of the header is matched ignoring case and in any order.
	/// </summary>
	/// <param name="newline">The line break of the file.</param>
	[Theory]
	[InlineData("\r\n")]
	[InlineData("\n")]
	[InlineData("\r")]
	public async Task ListAsync_Csv_AcceptsAnyLineBreak_SkipsBlankLines_AndMatchesColumnsIgnoringCase(string newline)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(newline);
		_ = Write("fleet.csv", string.Join(newline, "HOST,Name,Attributes.Site", "h1,a,ams", string.Empty, "h2,b,", string.Empty, "h3,c,par"));

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.csv"), Ct);

		// Assert
		Assert.Equal(["a", "b", "c"], NamesOf(entries));
		Assert.Equal(["h1", "h2", "h3"], [.. entries.Select(static entry => entry.Host)]);
		Assert.Equal("ams", entries[0].Attributes["Site"]);
		Assert.Empty(entries[1].Attributes);
	}

	/// <summary>
	/// Verifies the quoting of RFC 4180: a quoted field may hold a comma, a doubled quote and line breaks of both kinds, and the break is kept as it was written.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_ReadsQuotedFieldsWithCommasQuotesAndLineBreaks()
	{
		// Arrange
		_ = Write("fleet.csv", "name,host,attributes.note\r\n\"edge, one\",\"h\"\"1\",\"line1\r\nline2\nline3\"\r\n\"say \"\"hi\"\"\",h2,\"\"\r\n");

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.csv"), Ct);

		// Assert
		Assert.Equal(2, entries.Count);
		Assert.Equal("edge, one", entries[0].Name);
		Assert.Equal("h\"1", entries[0].Host);
		Assert.Equal("line1\r\nline2\nline3", entries[0].Attributes["note"]);
		Assert.Equal("say \"hi\"", entries[1].Name);
		Assert.Empty(entries[1].Attributes);
	}

	/// <summary>
	/// Verifies that the last row needs no line break after it, whether it ends with a quoted field or with a comma (an empty last cell).
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_WithoutAFinalLineBreak_ReadsTheLastRow()
	{
		// Arrange
		_ = Write("quoted.csv", "name,host\r\n\"a\",\"h\"");
		_ = Write("comma.csv", "name,host,attributes.note\r\na,h,");

		// Act
		DeviceInventoryEntry quoted = Assert.Single(await ReadAllAsync(NewSource("quoted.csv"), Ct));
		DeviceInventoryEntry comma = Assert.Single(await ReadAllAsync(NewSource("comma.csv"), Ct));

		// Assert
		Assert.Equal(new DeviceInventoryEntry { Name = "a", Host = "h" }, quoted);
		Assert.Equal(new DeviceInventoryEntry { Name = "a", Host = "h" }, comma);
	}

	/// <summary>
	/// Verifies that a byte order mark in front of the file is ignored and that non-ASCII text is read as it is.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_ReadsNonAsciiTextAfterAByteOrderMark()
	{
		// Arrange
		_ = WriteBytes("fleet.csv", [0xEF, 0xBB, 0xBF, .. _utf8.GetBytes("name,host\nZürich-1,h\n")]);

		// Act
		DeviceInventoryEntry entry = Assert.Single(await ReadAllAsync(NewSource("fleet.csv"), Ct));

		// Assert
		Assert.Equal("Zürich-1", entry.Name);
	}

	#endregion

	#region Empty files

	/// <summary>
	/// Verifies that a file with nothing in it, with white space only, with a byte order mark only, or with a header only is an inventory without entries.
	/// </summary>
	/// <param name="content">The bytes of the file as text; <c>BOM</c> stands for a byte order mark.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" \r\n\t ")]
	[InlineData("BOM")]
	[InlineData("name,host")]
	[InlineData("name,host\r\n")]
	[InlineData("name,host\r")]
	[InlineData("name,host\n")]
	[InlineData("name,host\r\n\r\n\r\n")]
	public async Task ListAsync_Csv_WithNoEntries_ListsNothing(string content)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(content);
		byte[] bytes = content.StartsWith("BOM", StringComparison.Ordinal) ? [0xEF, 0xBB, 0xBF, .. _utf8.GetBytes(content[3..])] : _utf8.GetBytes(content);
		_ = WriteBytes("fleet.csv", bytes);

		// Act
		List<DeviceInventoryEntry> entries = await ReadAllAsync(NewSource("fleet.csv"), Ct);

		// Assert
		Assert.Empty(entries);
	}

	#endregion

	#region Malformed files

	/// <summary>
	/// Verifies that text that is not CSV (a quote that is never closed, a quote inside an unquoted field, text after a closing quote, a row with too few or too many fields) is refused with one fixed text that quotes nothing.
	/// </summary>
	/// <param name="content">The content of the file.</param>
	[Theory]
	[InlineData("name,host\r\n\"SECRET-TOKEN,h\r\n")]
	[InlineData("name,host\r\na,SECRET\"TOKEN\r\n")]
	[InlineData("name,host\r\n\"a\"SECRET-TOKEN,h\r\n")]
	[InlineData("name,host\r\nSECRET-TOKEN\r\n")]
	[InlineData("name,host\r\na,h,SECRET-TOKEN\r\n")]
	[InlineData("name,host\r\n\"a\",\"h\"x\r\n")]
	public async Task ListAsync_Csv_WithMalformedText_IsRefusedWithFixedText(string content)
	{
		// Arrange
		_ = Write("fleet.csv", content);

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.csv"), FileDeviceInventorySource.NOT_VALID_CSV_MESSAGE, "SECRET");
	}

	/// <summary>
	/// Verifies that bytes that are not UTF-8 are refused as malformed.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_WithBytesThatAreNotUtf8_IsRefusedWithFixedText()
	{
		// Arrange
		_ = WriteBytes("fleet.csv", [.. _utf8.GetBytes("name,host\na,h-"), 0xFF, 0xFE, (byte)'\n']);

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.csv"), FileDeviceInventorySource.NOT_VALID_CSV_MESSAGE);
	}

	#endregion

	#region Headers that are not valid

	/// <summary>
	/// Verifies that a header that does not fit the format is refused with one fixed text: a missing name or host column, a column that is not part of the format, a column twice (whatever the case), an attribute column without a name, and a header of a different shape in a quoted cell.
	/// </summary>
	/// <param name="content">The content of the file.</param>
	[Theory]
	[InlineData("host\r\nh\r\n")]
	[InlineData("name\r\na\r\n")]
	[InlineData("name,host,password\r\na,h,SECRET-TOKEN\r\n")]
	[InlineData("name,host,Password\r\na,h,SECRET-TOKEN\r\n")]
	[InlineData("name,host,NAME\r\na,h,SECRET-TOKEN\r\n")]
	[InlineData("name,host,attributes.site,attributes.site\r\na,h,x,SECRET-TOKEN\r\n")]
	[InlineData("name,host,attributes.\r\na,h,SECRET-TOKEN\r\n")]
	[InlineData("name,host,attributes\r\na,h,SECRET-TOKEN\r\n")]
	[InlineData("name,host,attribute.site\r\na,h,SECRET-TOKEN\r\n")]
	[InlineData("name,host,\r\na,h,SECRET-TOKEN\r\n")]
	public async Task ListAsync_Csv_WithAHeaderThatIsNotValid_IsRefusedWithFixedText(string content)
	{
		// Arrange
		_ = Write("fleet.csv", content);

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.csv"), FileDeviceInventorySource.WRONG_SHAPE_MESSAGE, "SECRET-TOKEN", "assword");
	}

	#endregion

	#region Rows that are not valid

	/// <summary>
	/// Verifies that a row that cannot be a device target is refused with one fixed text: a missing name or host, a port that is not a whole number, has a sign or a space, or is outside 1 to 65535, a control character in an identifying field, and a blank cell of a column that does not allow it.
	/// </summary>
	/// <param name="row">The row, under the header <c>name,host,port,deviceType,credentialDomain,deviceKey</c>.</param>
	[Theory]
	[InlineData(",h,,,,")]
	[InlineData(" ,h,,,,")]
	[InlineData(" a,h,,,,")]
	[InlineData("a,h ,,,,")]
	[InlineData("a,,,,,")]
	[InlineData("a,h,abc,,,")]
	[InlineData("a,h,+22,,,")]
	[InlineData("a,h,-22,,,")]
	[InlineData("a,h, 22,,,")]
	[InlineData("a,h,22.5,,,")]
	[InlineData("a,h,0,,,")]
	[InlineData("a,h,65536,,,")]
	[InlineData("a,h,99999999999,,,")]
	[InlineData("\"a\nb\",h,,,,")]
	[InlineData("a,\"h\r\",,,,")]
	[InlineData("a\u2028b,h,,,,")]
	[InlineData("a,h\u2029x,,,,")]
	[InlineData("a,h,,cisco\u2028ios,,")]
	[InlineData("a,h,,,la\u2029b,")]
	[InlineData("a,h,,,,cmdb\u20281")]
	[InlineData("a,h,,\" \",,")]
	[InlineData("a,h,,,\"la\tb\",")]
	[InlineData("a,h,,,,\" \"")]
	public async Task ListAsync_Csv_WithARowThatIsNotValid_IsRefusedWithFixedText(string row)
	{
		// Arrange
		_ = Write("fleet.csv", "name,host,port,deviceType,credentialDomain,deviceKey\r\n" + row + "\r\n");

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.csv"), FileDeviceInventorySource.ENTRY_INVALID_MESSAGE);
	}

	/// <summary>
	/// Verifies that two rows with one name are refused, whatever the case, and that the message quotes no name.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_WithTwoRowsOfOneName_IsRefusedWithFixedText()
	{
		// Arrange
		_ = Write("fleet.csv", "name,host\r\nEdge-SECRET,h1\r\nedge-secret,h2\r\n");

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.csv"), FileDeviceInventorySource.DUPLICATE_NAME_MESSAGE, "SECRET", "secret");
	}

	#endregion

	#region Limits

	/// <summary>
	/// Verifies that a file over the size limit is refused and one at the limit is read.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_WithAFileOverTheSizeLimit_IsRefused_AndOneAtTheLimitIsRead()
	{
		// Arrange
		string atTheLimit = "name,host\r\na,h\r\n";
		_ = Write("limit.csv", atTheLimit.PadRight(64, '\n'));
		_ = Write("over.csv", atTheLimit.PadRight(65, '\n'));

		// Act
		List<DeviceInventoryEntry> read = await ReadAllAsync(NewSource("limit.csv", maxFileBytes: 64), Ct);

		// Assert
		Assert.Equal(["a"], NamesOf(read));
		await AssertRefusedAsync<InvalidDataException>(NewSource("over.csv", maxFileBytes: 64), FileDeviceInventorySource.FILE_TOO_LARGE_MESSAGE);
	}

	/// <summary>
	/// Verifies that more rows than the limit are refused and exactly the limit is read.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_WithMoreRowsThanTheLimit_IsRefused_AndExactlyTheLimitIsRead()
	{
		// Arrange
		_ = Write("two.csv", "name,host\r\na,h\r\nb,h\r\n");
		_ = Write("three.csv", "name,host\r\na,h\r\nb,h\r\nc,h\r\n");

		// Act
		List<DeviceInventoryEntry> read = await ReadAllAsync(NewSource("two.csv", maxEntries: 2), Ct);

		// Assert
		Assert.Equal(["a", "b"], NamesOf(read));
		await AssertRefusedAsync<InvalidDataException>(NewSource("three.csv", maxEntries: 2), FileDeviceInventorySource.TOO_MANY_ENTRIES_MESSAGE);
	}

	/// <summary>
	/// Verifies that a field longer than the limit is refused, in a quoted and in an unquoted cell, and in the header when a row uses the column, and that a field of exactly the limit is read.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_WithAFieldOverTheLimit_IsRefused_AndOneAtTheLimitIsRead()
	{
		// Arrange
		string at = new('x', 16);
		string over = new('x', 17);
		_ = Write("at.csv", $"name,host,attributes.{at}\r\n{at},h,{at}\r\n");
		_ = Write("plain.csv", $"name,host\r\n{over},h\r\n");
		_ = Write("quoted.csv", $"name,host\r\n\"{over}\",h\r\n");
		_ = Write("header.csv", $"name,host,attributes.{over}\r\na,h,v\r\n");

		// Act
		List<DeviceInventoryEntry> read = await ReadAllAsync(NewSource("at.csv", maxFieldChars: 16), Ct);

		// Assert
		Assert.Equal(at, Assert.Single(read).Name);
		string[] refused = ["plain.csv", "quoted.csv", "header.csv"];
		foreach (string file in refused)
		{
			await AssertRefusedAsync<InvalidDataException>(NewSource(file, maxFieldChars: 16), FileDeviceInventorySource.FIELD_TOO_LONG_MESSAGE, over);
		}
	}

	/// <summary>
	/// Verifies that the key of an attribute column is checked when the header is read, not only when a row has a value in the column: a key over the length limit or with a control character is refused though every cell of
	/// the column is empty, and though the file has no row at all.
	/// </summary>
	/// <param name="content">The content of the file, with a limit of 16 characters for a field.</param>
	/// <param name="expected">The fixed text of the refusal.</param>
	[Theory]
	[InlineData("name,host,attributes.xxxxxxxxxxxxxxxxx\r\na,h,\r\n", FileDeviceInventorySource.FIELD_TOO_LONG_MESSAGE)]
	[InlineData("name,host,attributes.xxxxxxxxxxxxxxxxx\r\n", FileDeviceInventorySource.FIELD_TOO_LONG_MESSAGE)]
	[InlineData("name,host,attributes.k\u0007\r\na,h,\r\n", FileDeviceInventorySource.ENTRY_INVALID_MESSAGE)]
	[InlineData("name,host,attributes.k\u0007\r\n", FileDeviceInventorySource.ENTRY_INVALID_MESSAGE)]
	public async Task ListAsync_Csv_WithAnAttributeKeyThatIsNotValidInTheHeader_IsRefusedEvenWhenNoRowUsesIt(string content, string expected)
	{
		// Arrange
		_ = Write("fleet.csv", content);

		// Act and Assert
		await AssertRefusedAsync<InvalidDataException>(NewSource("fleet.csv", maxFieldChars: 16), expected, "xxxxxxxxxxxxxxxxx");
	}

	/// <summary>
	/// Verifies the edge of the check above: a key of exactly the limit in the header, with every cell of its column empty, is accepted and gives entries without the attribute.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_WithAnAttributeKeyOfExactlyTheLimitAndEmptyCells_IsRead()
	{
		// Arrange
		_ = Write("fleet.csv", "name,host,attributes.xxxxxxxxxxxxxxxx\r\na,h,\r\n");

		// Act
		DeviceInventoryEntry entry = Assert.Single(await ReadAllAsync(NewSource("fleet.csv", maxFieldChars: 16), Ct));

		// Assert
		Assert.Equal(new DeviceInventoryEntry { Name = "a", Host = "h" }, entry);
	}

	/// <summary>
	/// Verifies that a refused file yields no entry at all, even when the rows before the bad one are fine.
	/// </summary>
	[Fact]
	public async Task ListAsync_Csv_WithABadRowAfterGoodOnes_YieldsNothing()
	{
		// Arrange
		_ = Write("partial.csv", "name,host\r\na,h\r\nb,h\r\nc\r\n");
		int seen = 0;

		// Act
		InvalidDataException failure = await Assert.ThrowsAsync<InvalidDataException>(async () =>
		{
			await foreach (DeviceInventoryEntry entry in NewSource("partial.csv").ListAsync(Ct))
			{
				seen += entry.Name.Length;
			}
		});

		// Assert
		Assert.Equal(0, seen);
		Assert.Equal(FileDeviceInventorySource.NOT_VALID_CSV_MESSAGE, failure.Message);
	}

	#endregion
}
