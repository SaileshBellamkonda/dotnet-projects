// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// What <see cref="FileDeviceLifecycleSource"/> reads from a file. A file that is not in the format fails as a whole, a row that is bad is skipped and reported,
/// and a report must never see a date that the file does not state. Paths and limits are in the other part of this class.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FileDeviceLifecycleSourceTests
{
	private const string CSV_HEADER = "manufacturer,model,partNumber,endOfSale,endOfSoftwareMaintenance,endOfSecurityUpdates,endOfSupport,reference\r\n";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public void Options_Defaults_AreTheLimitsOfTheInventoryFile()
	{
		DeviceLifecycleFileOptions options = new() { Root = "/data", Path = "lifecycle.json" };

		Assert.Equal("file", options.Name);
		Assert.Equal(4 * 1024 * 1024, options.MaxFileBytes);
		Assert.Equal(10_000, options.MaxRows);
		Assert.Equal(1024, options.MaxFieldChars);
	}

	[Fact]
	public async Task ListDetailedAsync_Json_ReadsEveryMember()
	{
		using TempDirectory root = new();
		root.Write(
			"lifecycle.json",
			"""
			[
				{
					"manufacturer": "Cisco",
					"model": "C9300-48P",
					"partNumber": "C9300-48P-E",
					"endOfSale": "2025-10-31",
					"endOfSoftwareMaintenance": "2026-10-31",
					"endOfSecurityUpdates": "2028-10-31",
					"endOfSupport": "2030-10-31",
					"reference": "EOL-12345"
				},
				{ "Manufacturer": "Juniper", "MODEL": "EX4300", "partNumber": null }
			]
			""");

		LifecycleListing listing = await Create(root, "lifecycle.json", name: "vendor-file").ListDetailedAsync(Ct);

		Assert.Empty(listing.SkippedRows);
		Assert.Equal(
			[
				new DeviceLifecycleRecord("Cisco", "C9300-48P", "C9300-48P-E", new DateOnly(2025, 10, 31), new DateOnly(2026, 10, 31), new DateOnly(2028, 10, 31), new DateOnly(2030, 10, 31), "vendor-file", "EOL-12345"),
				new DeviceLifecycleRecord("Juniper", "EX4300", null, null, null, null, null, "vendor-file", null),
			],
			listing.Records);
	}

	[Fact]
	public async Task ListDetailedAsync_Csv_ReadsColumnsInAnyOrderAndCase()
	{
		using TempDirectory root = new();
		root.Write("lifecycle.csv", "ENDOFSUPPORT,Model,manufacturer,PartNumber\r\n2030-10-31,C9300-48P,Cisco,\r\n");

		LifecycleListing listing = await Create(root, "lifecycle.csv").ListDetailedAsync(Ct);

		Assert.Equal([new DeviceLifecycleRecord("Cisco", "C9300-48P", null, null, null, null, new DateOnly(2030, 10, 31), "file", null)], listing.Records);
		Assert.Empty(listing.SkippedRows);
	}

	/// <summary>A quoted line break belongs to its field, so it does not split the row. It is a control character, which no value of the package holds.</summary>
	[Fact]
	public async Task ListDetailedAsync_CsvQuotedFields_KeepCommasAndQuotesAndSkipALineBreak()
	{
		using TempDirectory root = new();
		root.Write(
			"lifecycle.csv",
			CSV_HEADER
			+ "\"Cisco, Inc.\",\"C9300 \"\"48P\"\"\",,,,,2030-10-31,\"a,b\"\r\n"
			+ "Cisco,broken,,,,,,\"first line\r\nsecond, line\nthird\"\r\n"
			+ "Juniper,EX4300,,,,,,\r\n");

		LifecycleListing listing = await Create(root, "lifecycle.csv").ListDetailedAsync(Ct);

		Assert.Equal(["Cisco, Inc.", "Juniper"], listing.Records.Select(record => record.Manufacturer));
		Assert.Equal("C9300 \"48P\"", listing.Records[0].Model);
		Assert.Equal("a,b", listing.Records[0].Reference);
		Assert.Equal(new SkippedLifecycleRow { Source = "file", Reference = "2", Reason = SkippedLifecycleRowReason.InvalidField }, Assert.Single(listing.SkippedRows));
	}

	[Theory]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"C9300\"}]")]
	[InlineData("lifecycle.CSV", "manufacturer,model\r\nCisco,C9300\r\n")]
	public async Task ListDetailedAsync_ByteOrderMark_IsNotPartOfTheText(string file, string content)
	{
		using TempDirectory root = new();
		root.WriteBytes(file, [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(content)]);

		LifecycleListing listing = await Create(root, file).ListDetailedAsync(Ct);

		Assert.Equal("Cisco", Assert.Single(listing.Records).Manufacturer);
	}

	[Theory]
	[InlineData("lifecycle.json", "")]
	[InlineData("lifecycle.json", "[]")]
	[InlineData("lifecycle.csv", "")]
	[InlineData("lifecycle.csv", "manufacturer,model\r\n")]
	public async Task ListDetailedAsync_NothingToRead_GivesAnEmptyListing(string file, string content)
	{
		using TempDirectory root = new();
		root.Write(file, content);

		LifecycleListing listing = await Create(root, file).ListDetailedAsync(Ct);

		Assert.Empty(listing.Records);
		Assert.Empty(listing.SkippedRows);
	}

	[Theory]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"C9300\",\"endOfLife\":\"secret-value\"}]")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"C9300\",\"source\":\"secret-value\"}]")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"C9300\",\"MODEL\":\"secret-value\"}]")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"secret-value\"")]
	[InlineData("lifecycle.json", "{\"manufacturer\":\"Cisco\",\"model\":\"secret-value\"}")]
	[InlineData("lifecycle.csv", "manufacturer,model,endOfLife\r\nCisco,C9300,secret-value\r\n")]
	[InlineData("lifecycle.csv", "manufacturer,model,Model\r\nCisco,C9300,secret-value\r\n")]
	[InlineData("lifecycle.csv", "model\r\nsecret-value\r\n")]
	[InlineData("lifecycle.csv", "manufacturer\r\nsecret-value\r\n")]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,\"secret-value\r\n")]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,secret\"value\r\n")]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,\"secret\"value\r\n")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"C9300\",\"model\":\"secret-value\"}]")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"\\ud800\",\"model\":\"secret-value\"}]")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":17,\"model\":\"C9300\",\"endOfLife\":\"secret-value\"}]")]
	public async Task ListDetailedAsync_NotInTheFormat_FailsWithFixedText(string file, string content)
	{
		using TempDirectory root = new();
		root.Write(file, content);
		FileDeviceLifecycleSource source = Create(root, file);

		InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => source.ListDetailedAsync(Ct));

		Assert.Equal(FileDeviceLifecycleSource.INVALID_FILE_MESSAGE, exception.Message);
		Assert.Null(exception.InnerException);
	}

	/// <summary>A date is <c>yyyy-MM-dd</c> and nothing else: another form that was read leniently could move an end of support by months.</summary>
	[Theory]
	[InlineData("2026-1-5")]
	[InlineData("05/01/2026")]
	[InlineData("2026-02-30")]
	[InlineData("2026-01-05T00:00:00Z")]
	[InlineData(" 2026-01-05")]
	[InlineData("soon")]
	public async Task ListDetailedAsync_DateInAnotherForm_SkipsTheRowAndListsTheOthers(string date)
	{
		using TempDirectory root = new();
		root.Write("lifecycle.csv", $"manufacturer,model,endOfSupport\r\nCisco,first,2030-01-01\r\nCisco,second,{date}\r\nCisco,third,2030-01-01\r\n");
		root.Write(
			"lifecycle.json",
			$$"""
			[
				{ "manufacturer": "Cisco", "model": "first", "endOfSupport": "2030-01-01" },
				{ "manufacturer": "Cisco", "model": "second", "endOfSupport": "{{date}}" },
				{ "manufacturer": "Cisco", "model": "third", "endOfSupport": "2030-01-01" }
			]
			""");

		foreach (string file in (string[])["lifecycle.csv", "lifecycle.json"])
		{
			LifecycleListing listing = await Create(root, file).ListDetailedAsync(Ct);

			Assert.Equal(["first", "third"], listing.Records.Select(record => record.Model));
			Assert.Equal(new SkippedLifecycleRow { Source = "file", Reference = "2", Reason = SkippedLifecycleRowReason.InvalidField }, Assert.Single(listing.SkippedRows));
		}
	}

	[Theory]
	[InlineData("lifecycle.csv", "manufacturer,model\r\n,C9300\r\n", SkippedLifecycleRowReason.MissingManufacturer)]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,\r\n", SkippedLifecycleRowReason.MissingModel)]
	[InlineData("lifecycle.json", "[{\"model\":\"C9300\"}]", SkippedLifecycleRowReason.MissingManufacturer)]
	[InlineData("lifecycle.json", "[{\"manufacturer\":null,\"model\":\"C9300\"}]", SkippedLifecycleRowReason.MissingManufacturer)]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"  \"}]", SkippedLifecycleRowReason.MissingModel)]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"C9\\u0007\"}]", SkippedLifecycleRowReason.InvalidField)]
	[InlineData("lifecycle.csv", "manufacturer,model,reference\r\nCisco,C9300,bad\u0007\r\n", SkippedLifecycleRowReason.InvalidField)]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco\r\n", SkippedLifecycleRowReason.Unreadable)]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,C9300,extra\r\n", SkippedLifecycleRowReason.Unreadable)]
	[InlineData("lifecycle.json", "[null]", SkippedLifecycleRowReason.Unreadable)]
	[InlineData("lifecycle.json", "[17]", SkippedLifecycleRowReason.Unreadable)]
	[InlineData("lifecycle.json", "[\"Cisco,C9300\"]", SkippedLifecycleRowReason.Unreadable)]
	[InlineData("lifecycle.json", "[[{\"manufacturer\":\"Cisco\",\"model\":\"C9300\"}]]", SkippedLifecycleRowReason.Unreadable)]
	[InlineData("lifecycle.json", "[{\"manufacturer\":17,\"model\":\"C9300\"}]", SkippedLifecycleRowReason.InvalidField)]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":true}]", SkippedLifecycleRowReason.InvalidField)]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"C9300\",\"endOfSupport\":2030}]", SkippedLifecycleRowReason.InvalidField)]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"C9300\",\"reference\":{\"a\":[1]}}]", SkippedLifecycleRowReason.InvalidField)]
	public async Task ListDetailedAsync_BadRow_IsSkippedWithItsReason(string file, string content, SkippedLifecycleRowReason reason)
	{
		using TempDirectory root = new();
		root.Write(file, content);

		LifecycleListing listing = await Create(root, file).ListDetailedAsync(Ct);

		Assert.Empty(listing.Records);
		Assert.Equal(new SkippedLifecycleRow { Source = "file", Reference = "1", Reason = reason }, Assert.Single(listing.SkippedRows));
	}

	/// <summary>A row that cannot be read as one row does not take its neighbours with it, and it keeps its place in the count of rows.</summary>
	[Theory]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,first\r\nCisco\r\nCisco,third\r\n")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"first\"},\"second\",{\"manufacturer\":\"Cisco\",\"model\":\"third\"}]")]
	public async Task ListDetailedAsync_UnreadableRow_ListsTheOthers(string file, string content)
	{
		using TempDirectory root = new();
		root.Write(file, content);

		LifecycleListing listing = await Create(root, file).ListDetailedAsync(Ct);

		Assert.Equal(["first", "third"], listing.Records.Select(record => record.Model));
		Assert.Equal(new SkippedLifecycleRow { Source = "file", Reference = "2", Reason = SkippedLifecycleRowReason.Unreadable }, Assert.Single(listing.SkippedRows));
	}

	/// <summary>Text that is not UTF-8, and an escape that names no character, would otherwise be replaced or surface as an exception that quotes the text.</summary>
	[Theory]
	[InlineData("lifecycle.json")]
	[InlineData("lifecycle.csv")]
	public async Task ListDetailedAsync_NotUtf8_FailsWithFixedText(string file)
	{
		using TempDirectory root = new();
		root.WriteBytes(file, [.. "manufacturer,model\r\nCisco,"u8, 0xC3, 0x28, .. "\r\n"u8]);
		FileDeviceLifecycleSource source = Create(root, file);

		InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => source.ListDetailedAsync(Ct));

		Assert.Equal(FileDeviceLifecycleSource.INVALID_FILE_MESSAGE, exception.Message);
		Assert.Null(exception.InnerException);
	}

	[Fact]
	public async Task ListAsync_GivesTheRecordsWithoutTheSkippedRows()
	{
		using TempDirectory root = new();
		root.Write("lifecycle.csv", "manufacturer,model\r\nCisco,first\r\n,second\r\nCisco,third\r\n");
		FileDeviceLifecycleSource source = Create(root, "lifecycle.csv", name: "vendor-file");
		List<DeviceLifecycleRecord> records = [];

		await foreach (DeviceLifecycleRecord record in source.ListAsync(Ct))
		{
			records.Add(record);
		}

		Assert.Equal("vendor-file", source.Name);
		Assert.Equal(["first", "third"], records.Select(record => record.Model));
	}

	[Fact]
	public async Task ListDetailedAsync_CancelledToken_Throws()
	{
		using TempDirectory root = new();
		root.Write("lifecycle.json", "[]");
		FileDeviceLifecycleSource source = Create(root, "lifecycle.json");
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.ListDetailedAsync(cancelled.Token));
	}

	private static FileDeviceLifecycleSource Create(
		TempDirectory root,
		string path,
		string name = DeviceLifecycleFileOptions.DEFAULT_NAME,
		int maxFileBytes = DeviceLifecycleFileOptions.DEFAULT_MAX_FILE_BYTES,
		int maxRows = DeviceLifecycleFileOptions.DEFAULT_MAX_ROWS,
		int maxFieldChars = DeviceLifecycleFileOptions.DEFAULT_MAX_FIELD_CHARS) =>
		new(new DeviceLifecycleFileOptions { Root = root.Path, Path = path, Name = name, MaxFileBytes = maxFileBytes, MaxRows = maxRows, MaxFieldChars = maxFieldChars });
}
