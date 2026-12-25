// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// What the file source refuses before it gives anything: a file outside its root and a file over a limit. Every refusal is a fixed text, because the path and the
/// content may be the thing a caller must not learn.
/// </summary>
public sealed partial class FileDeviceLifecycleSourceTests
{
	private const string ONE_ROW = "manufacturer,model\r\nCisco,C9300\r\n";

	[Theory]
	[InlineData("relative/root", "lifecycle.json", "file")]
	[InlineData("/data", "lifecycle.txt", "file")]
	[InlineData("/data", " ", "file")]
	[InlineData("/data", "lifecycle.json", "no spaces allowed")]
	[InlineData("/data", "lifecycle.json", "")]
	public void Constructor_BadRootPathOrName_Throws(string root, string path, string name)
	{
		ArgumentNullException.ThrowIfNull(root);
		string fullRoot = root.StartsWith('/') ? Path.GetFullPath(root) : root;

		Assert.ThrowsAny<ArgumentException>(() => new FileDeviceLifecycleSource(new DeviceLifecycleFileOptions { Root = fullRoot, Path = path, Name = name }));
	}

	[Theory]
	[InlineData(63, 1, 16)]
	[InlineData((64 * 1024 * 1024) + 1, 1, 16)]
	[InlineData(64, 0, 16)]
	[InlineData(64, 1_000_001, 16)]
	[InlineData(64, 1, 15)]
	[InlineData(64, 1, 65_537)]
	public void Constructor_LimitOutOfRange_Throws(int maxFileBytes, int maxRows, int maxFieldChars)
	{
		DeviceLifecycleFileOptions options = new() { Root = Path.GetFullPath("/data"), Path = "lifecycle.json", MaxFileBytes = maxFileBytes, MaxRows = maxRows, MaxFieldChars = maxFieldChars };

		Assert.Throws<ArgumentOutOfRangeException>(() => new FileDeviceLifecycleSource(options));
	}

	[Fact]
	public void Constructor_NullOptions_Throws() => Assert.Throws<ArgumentNullException>(() => new FileDeviceLifecycleSource(null!));

	[Fact]
	public async Task ListDetailedAsync_PathThatClimbsOutOfTheRoot_IsRefused()
	{
		using TempDirectory area = new();
		area.Write("outside.csv", ONE_ROW);
		Directory.CreateDirectory(area.Combine("root"));

		await AssertUnavailableAsync(area.Combine("root"), "../outside.csv", area.Path);
	}

	[Fact]
	public async Task ListDetailedAsync_RootedPathOutsideTheRoot_IsRefused()
	{
		using TempDirectory area = new();
		string outside = area.Write("outside.csv", ONE_ROW);
		Directory.CreateDirectory(area.Combine("root"));

		await AssertUnavailableAsync(area.Combine("root"), outside, area.Path);
	}

	[Fact]
	public async Task ListDetailedAsync_RootedPathInsideTheRoot_IsRead()
	{
		using TempDirectory root = new();
		string inside = root.Write(Path.Combine("sub", "lifecycle.csv"), ONE_ROW);

		LifecycleListing listing = await Create(root, inside).ListDetailedAsync(Ct);

		Assert.Single(listing.Records);
	}

	[Fact]
	public async Task ListDetailedAsync_FileLinkThatLeavesTheRoot_IsRefused()
	{
		using TempDirectory area = new();
		string outside = area.Write("outside.csv", ONE_ROW);
		Directory.CreateDirectory(area.Combine("root"));
		TempDirectory.CreateLinkOrSkip(area.Combine("root", "lifecycle.csv"), outside, directory: false);

		await AssertUnavailableAsync(area.Combine("root"), "lifecycle.csv", area.Path);
	}

	[Fact]
	public async Task ListDetailedAsync_DirectoryLinkThatLeavesTheRoot_IsRefused()
	{
		using TempDirectory area = new();
		area.Write(Path.Combine("other", "lifecycle.csv"), ONE_ROW);
		Directory.CreateDirectory(area.Combine("root"));
		TempDirectory.CreateLinkOrSkip(area.Combine("root", "linked"), area.Combine("other"), directory: true);

		await AssertUnavailableAsync(area.Combine("root"), "linked/lifecycle.csv", area.Path);
	}

	[Theory]
	[InlineData("missing.csv")]
	[InlineData("folder.csv")]
	[InlineData("life\0cycle.csv")]
	public async Task ListDetailedAsync_NoSuchFile_IsRefused(string path)
	{
		using TempDirectory root = new();
		Directory.CreateDirectory(root.Combine("folder.csv"));

		await AssertUnavailableAsync(root.Path, path, root.Path);
	}

	[Theory]
	[InlineData(@"\\server\share\lifecycle.csv")]
	[InlineData(@"\\?\C:\lifecycle.csv")]
	public async Task ListDetailedAsync_NetworkAndDeviceForms_AreRefused(string path)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "These forms are only special on Windows.");
		using TempDirectory root = new();

		await AssertUnavailableAsync(root.Path, path, root.Path);
	}

	/// <summary>The content is not a lifecycle file, so the size message shows that nothing was parsed.</summary>
	[Theory]
	[InlineData("lifecycle.json")]
	[InlineData("lifecycle.csv")]
	public async Task ListDetailedAsync_FileOverTheSizeLimit_FailsBeforeItIsParsed(string file)
	{
		using TempDirectory root = new();
		root.Write(file, new string('{', 65));

		await AssertInvalidAsync(Create(root, file, maxFileBytes: 64), FileDeviceLifecycleSource.FILE_TOO_LARGE_MESSAGE);
	}

	[Fact]
	public async Task ListDetailedAsync_FileOfExactlyTheSizeLimit_IsRead()
	{
		using TempDirectory root = new();
		root.Write("lifecycle.csv", "manufacturer,model\r\nCisco," + new string('m', 64 - 28) + "\r\n");

		LifecycleListing listing = await Create(root, "lifecycle.csv", maxFileBytes: 64).ListDetailedAsync(Ct);

		Assert.Single(listing.Records);
	}

	/// <summary>Rows that are skipped count too: otherwise a file of bad rows would have no limit.</summary>
	[Theory]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,a\r\nCisco,b\r\nCisco,c\r\n")]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,a\r\n,b\r\n,c\r\n")]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,a\r\nCisco,b\r\nCisco,c\r\nCisco,\"never closed\r\n")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"Cisco\",\"model\":\"a\"},{\"model\":\"b\"},{\"model\":\"c\"}]")]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,a\r\nb\r\nc\r\n")]
	[InlineData("lifecycle.json", "[1,2,3]")]
	public async Task ListDetailedAsync_MoreRowsThanTheLimit_Fails(string file, string content)
	{
		using TempDirectory root = new();
		root.Write(file, content);

		await AssertInvalidAsync(Create(root, file, maxRows: 2), FileDeviceLifecycleSource.TOO_MANY_ROWS_MESSAGE);
	}

	[Fact]
	public async Task ListDetailedAsync_AsManyRowsAsTheLimit_IsRead()
	{
		using TempDirectory root = new();
		root.Write("lifecycle.csv", "manufacturer,model\r\nCisco,a\r\n\r\nCisco,b\r\n");

		LifecycleListing listing = await Create(root, "lifecycle.csv", maxRows: 2).ListDetailedAsync(Ct);

		Assert.Equal(2, listing.Records.Count);
	}

	[Theory]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,12345678901234567\r\n")]
	[InlineData("lifecycle.csv", "manufacturer,model\r\nCisco,C9300,12345678901234567\r\n")]
	[InlineData("lifecycle.csv", "manufacturer,model,reference\r\nCisco,C9300,\"12345678\r\n901234567\"\r\n")]
	[InlineData("lifecycle.json", "[{\"manufacturer\":\"12345678901234567\",\"model\":\"C9300\"}]")]
	public async Task ListDetailedAsync_FieldOverTheLimit_Fails(string file, string content)
	{
		using TempDirectory root = new();
		root.Write(file, content);

		await AssertInvalidAsync(Create(root, file, maxFieldChars: 16), FileDeviceLifecycleSource.FIELD_TOO_LONG_MESSAGE);
	}

	private static async Task AssertInvalidAsync(FileDeviceLifecycleSource source, string message)
	{
		InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => source.ListDetailedAsync(Ct));

		Assert.Equal(message, exception.Message);
	}

	private static async Task AssertUnavailableAsync(string root, string path, string secret)
	{
		FileDeviceLifecycleSource source = new(new DeviceLifecycleFileOptions { Root = root, Path = path });

		IOException exception = await Assert.ThrowsAsync<IOException>(() => source.ListDetailedAsync(Ct));

		Assert.Equal(FileDeviceLifecycleSource.FILE_UNAVAILABLE_MESSAGE, exception.Message);
		Assert.DoesNotContain(secret, exception.ToString(), StringComparison.Ordinal);
	}
}
