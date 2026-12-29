// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Tests of <see cref="FileIntendedConfigSource"/> over a temporary directory. The expectations are the confinement rules of the package: one file for each device key or name
/// below the root, links resolved and kept inside it, a size cap, and failures whose text names no path.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileIntendedConfigSourceTests : IDisposable
{
	private readonly string _folder = Directory.CreateTempSubdirectory("nettiller-intended-").FullName;

	private readonly string _root;

	public FileIntendedConfigSourceTests() => _root = Directory.CreateDirectory(Path.Combine(_folder, "intended")).FullName;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => Directory.Delete(_folder, recursive: true);

	[Fact]
	public async Task GetAsync_WithAFileOfTheDeviceKey_ReadsItBeforeTheOneOfTheName()
	{
		// Arrange
		Write("cmdb-100.cfg", "hostname by-key");
		Write("edge-1.cfg", "hostname by-name");

		// Act
		string? text = await Source().GetAsync(Entry("cmdb-100", "edge-1"), Ct);

		// Assert
		Assert.Equal("hostname by-key", text);
	}

	[Fact]
	public async Task GetAsync_WithoutAFileOfTheDeviceKey_ReadsTheOneOfTheName()
	{
		// Arrange
		Write("edge-1.cfg", "hostname by-name");

		// Act
		string? text = await Source().GetAsync(Entry("cmdb-100", "edge-1"), Ct);

		// Assert
		Assert.Equal("hostname by-name", text);
	}

	[Theory]
	[InlineData("edge-1")]
	[InlineData(null)]
	public async Task GetAsync_WithoutAFile_GivesNothing(string? name)
	{
		// Act
		string? text = await Source().GetAsync(Entry("cmdb-100", name), Ct);

		// Assert
		Assert.Null(text);
	}

	[Theory]
	[InlineData("../outside")]
	[InlineData("..\\outside")]
	[InlineData("sub/inner")]
	[InlineData("..")]
	[InlineData(".")]
	[InlineData("a\0b")]
	public async Task GetAsync_WithAKeyThatIsNoFileName_NeverUsesItAsAPath(string deviceKey)
	{
		// Arrange: files that such a key would reach as a path.
		await File.WriteAllTextAsync(Path.Combine(_folder, "outside.cfg"), "hostname outside", Ct);
		_ = Directory.CreateDirectory(Path.Combine(_root, "sub"));
		Write(Path.Combine("sub", "inner.cfg"), "hostname inner");

		// Act
		string? text = await Source().GetAsync(Entry(deviceKey, name: null), Ct);

		// Assert
		Assert.Null(text);
	}

	[Fact]
	public async Task GetAsync_WithAnAbsolutePathAsKey_DoesNotReadIt()
	{
		// Arrange
		string outside = Path.Combine(_folder, "outside");
		await File.WriteAllTextAsync(outside + ".cfg", "hostname outside", Ct);

		// Act
		string? text = await Source().GetAsync(Entry(outside, "edge-1"), Ct);

		// Assert
		Assert.Null(text);
	}

	[Fact]
	public async Task GetAsync_WithALinkThatLeavesTheRoot_IsRefusedWithoutNamingAPath()
	{
		// Arrange
		string outside = Path.Combine(_folder, "outside.cfg");
		await File.WriteAllTextAsync(outside, "hostname outside", Ct);
		CreateLinkOrSkip(Path.Combine(_root, "cmdb-100.cfg"), outside);

		// Act
		IOException exception = await Assert.ThrowsAsync<IOException>(() => Source().GetAsync(Entry("cmdb-100", "edge-1"), Ct));

		// Assert
		Assert.DoesNotContain("outside", exception.ToString().Split(" at ")[0], StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
	}

	[Fact]
	public async Task GetAsync_WithALinkThatLeadsNowhere_IsRefused()
	{
		// Arrange
		CreateLinkOrSkip(Path.Combine(_root, "cmdb-100.cfg"), Path.Combine(_root, "missing"));

		// Act and assert
		_ = await Assert.ThrowsAsync<IOException>(() => Source().GetAsync(Entry("cmdb-100", "edge-1"), Ct));
	}

	[Fact]
	public async Task GetAsync_WithALinkThatStaysInTheRoot_ReadsIt()
	{
		// Arrange
		Write("shared.txt", "hostname shared");
		CreateLinkOrSkip(Path.Combine(_root, "cmdb-100.cfg"), Path.Combine(_root, "shared.txt"));

		// Act
		string? text = await Source().GetAsync(Entry("cmdb-100", "edge-1"), Ct);

		// Assert
		Assert.Equal("hostname shared", text);
	}

	[Fact]
	public async Task GetAsync_WithARootThatIsALink_ReadsTheFilesBehindIt()
	{
		// Arrange
		Write("cmdb-100.cfg", "hostname linked-root");
		string link = Path.Combine(_folder, "current");
		try
		{
			_ = Directory.CreateSymbolicLink(link, _root);
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
		{
			Assert.Skip($"Symbolic links cannot be created here: {ex.GetType().Name}.");
		}

		// Act
		string? text = await new FileIntendedConfigSource(link).GetAsync(Entry("cmdb-100", "edge-1"), Ct);

		// Assert
		Assert.Equal("hostname linked-root", text);
	}

	[Theory]
	[InlineData(10, true)]
	[InlineData(11, false)]
	public async Task GetAsync_WithAFileOverTheSizeCap_IsRefused(int bytes, bool accepted)
	{
		// Arrange
		Write("cmdb-100.cfg", new string('a', bytes));
		FileIntendedConfigSource source = new(_root, maxFileBytes: 10);

		// Act
		Exception? exception = await Record.ExceptionAsync(() => source.GetAsync(Entry("cmdb-100", "edge-1"), Ct));

		// Assert
		Assert.Equal(accepted, exception is null);
		if (!accepted)
		{
			Assert.IsType<InvalidDataException>(exception);
			Assert.DoesNotContain("cmdb-100", exception.Message, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task GetAsync_WithAByteOrderMark_LeavesItOut()
	{
		// Arrange
		File.WriteAllBytes(Path.Combine(_root, "cmdb-100.cfg"), [.. Encoding.UTF8.Preamble, .. "hostname bom"u8]);

		// Act
		string? text = await Source().GetAsync(Entry("cmdb-100", "edge-1"), Ct);

		// Assert
		Assert.Equal("hostname bom", text);
	}

	[Fact]
	public async Task GetAsync_WithAFileThatIsNotUtf8_IsRefusedWithoutItsBytes()
	{
		// Arrange
		File.WriteAllBytes(Path.Combine(_root, "cmdb-100.cfg"), [0x68, 0xFF, 0xFE, 0x68]);

		// Act
		InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => Source().GetAsync(Entry("cmdb-100", "edge-1"), Ct));

		// Assert
		Assert.Null(exception.InnerException);
		Assert.DoesNotContain("FF", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetAsync_WithADirectoryInThePlaceOfTheFile_IsRefused()
	{
		// Arrange
		_ = Directory.CreateDirectory(Path.Combine(_root, "cmdb-100.cfg"));

		// Act and assert
		_ = await Assert.ThrowsAsync<IOException>(() => Source().GetAsync(Entry("cmdb-100", "edge-1"), Ct));
	}

	[Fact]
	public async Task GetAsync_WithARootThatDoesNotExist_IsRefused()
	{
		// Arrange: a wrong root must not read as a fleet without intended configurations.
		FileIntendedConfigSource source = new(Path.Combine(_folder, "nowhere"));

		// Act and assert
		IOException exception = await Assert.ThrowsAsync<IOException>(() => source.GetAsync(Entry("cmdb-100", "edge-1"), Ct));
		Assert.DoesNotContain("nowhere", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetAsync_WithACancelledToken_IsCancelled()
	{
		// Arrange
		Write("cmdb-100.cfg", "hostname edge-1");

		// Act and assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Source().GetAsync(Entry("cmdb-100", "edge-1"), new CancellationToken(canceled: true)));
	}

	[Theory]
	[InlineData("intended")]
	[InlineData("")]
	public void Constructor_WithARootThatIsNotAbsolute_IsRefused(string root)
	{
		// Act and assert: a relative root would follow the working directory of the process.
		_ = Assert.ThrowsAny<ArgumentException>(() => new FileIntendedConfigSource(root));
	}

	[Fact]
	public void Constructor_WithoutRoomForAByte_IsRefused()
	{
		// Act and assert
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new FileIntendedConfigSource(_root, maxFileBytes: 0));
	}

	private static ConfigArchiveEntry Entry(string deviceKey, string? name) => new()
	{
		DeviceKey = deviceKey,
		Name = name,
		Source = ConfigSource.Running,
		DeviceType = "cisco_ios",
		Text = "hostname edge-1",
		Sha256 = "aa",
		CapturedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
	};

	private static void CreateLinkOrSkip(string linkPath, string target)
	{
		try
		{
			_ = File.CreateSymbolicLink(linkPath, target);
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
		{
			Assert.Skip($"Symbolic links cannot be created here: {ex.GetType().Name}.");
		}
	}

	private FileIntendedConfigSource Source() => new(_root);

	private void Write(string name, string text) => File.WriteAllText(Path.Combine(_root, name), text);
}
