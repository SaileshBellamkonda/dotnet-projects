// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.Versioning;

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of <see cref="FileDeviceInventorySource"/>: the options, the limits, the confinement of the file to its root, cancellation, and that a refused file yields nothing. The two formats have their own files of tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FileDeviceInventorySourceTests : IDisposable
{
	private const string VALID_JSON = """[{"name":"edge-1","host":"10.0.0.1"},{"name":"edge-2","host":"10.0.0.2"}]""";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

	private readonly TempDirectory _temp = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private string Root => _temp.Combine("inventory");

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	private static string[] NamesOf(IEnumerable<DeviceInventoryEntry> entries) => [.. entries.Select(static entry => entry.Name)];

	private string Write(string fileName, string content) => _temp.WriteFile(Path.Combine("inventory", fileName), _utf8.GetBytes(content));

	private string WriteBytes(string fileName, byte[] content) => _temp.WriteFile(Path.Combine("inventory", fileName), content);

	private FileDeviceInventorySource NewSource(string fileName, int maxFileBytes = DeviceInventoryFileOptions.DEFAULT_MAX_FILE_BYTES, int maxEntries = DeviceInventoryFileOptions.DEFAULT_MAX_ENTRIES, int maxFieldChars = DeviceInventoryFileOptions.DEFAULT_MAX_FIELD_CHARS, string? root = null, string name = DeviceInventoryFileOptions.DEFAULT_NAME) =>
		new(new DeviceInventoryFileOptions { Root = root ?? Root, Path = fileName, Name = name, MaxFileBytes = maxFileBytes, MaxEntries = maxEntries, MaxFieldChars = maxFieldChars });

	private static async Task<List<DeviceInventoryEntry>> ReadAllAsync(FileDeviceInventorySource source, CancellationToken cancellationToken = default)
	{
		List<DeviceInventoryEntry> entries = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(cancellationToken))
		{
			entries.Add(entry);
		}

		return entries;
	}

	/// <summary>Reads the file and asserts that it is refused with the exception type and the fixed text, and that nothing of the file or of the paths appears in the message.</summary>
	private async Task AssertRefusedAsync<TException>(FileDeviceInventorySource source, string expectedMessage, params IEnumerable<string> mustNotAppear)
		where TException : Exception
	{
		TException failure = await Assert.ThrowsAsync<TException>(() => ReadAllAsync(source, Ct));

		Assert.Equal(expectedMessage, failure.Message);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain(Root, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(".json", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(".csv", failure.Message, StringComparison.Ordinal);
		foreach (string text in mustNotAppear)
		{
			Assert.DoesNotContain(text, failure.Message, StringComparison.Ordinal);
		}
	}

	#region Options

	/// <summary>
	/// Verifies the defaults and the name of a source, and that the extension decides the format whatever its case.
	/// </summary>
	[Fact]
	public void Constructor_WithDefaults_NamesTheSourceFileAndAcceptsBothExtensions()
	{
		// Act
		FileDeviceInventorySource source = NewSource("devices.JSON");
		FileDeviceInventorySource csv = NewSource("devices.Csv", name: "csv.fleet");
		DeviceInventoryFileOptions options = new() { Root = Root, Path = "a.json" };

		// Assert
		Assert.Equal("file", source.Name);
		Assert.Equal("csv.fleet", csv.Name);
		Assert.Equal(4 * 1024 * 1024, options.MaxFileBytes);
		Assert.Equal(10_000, options.MaxEntries);
		Assert.Equal(1024, options.MaxFieldChars);
		Assert.Equal(DeviceInventoryFileOptions.DEFAULT_NAME, options.Name);
	}

	/// <summary>
	/// Verifies that the options are checked when the source is created, and that the argument error does not quote the root or the file.
	/// </summary>
	/// <param name="case">The case: which option is made bad.</param>
	[Theory]
	[InlineData("null-root")]
	[InlineData("blank-root")]
	[InlineData("relative-root")]
	[InlineData("null-char-root")]
	[InlineData("blank-path")]
	[InlineData("no-extension")]
	[InlineData("other-extension")]
	[InlineData("blank-name")]
	[InlineData("name-with-space")]
	public void Constructor_WithABadOption_Throws(string @case)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(@case);
		string root = @case switch
		{
			"null-root" => null!,
			"blank-root" => " ",
			"relative-root" => "relative/root",
			"null-char-root" => Root + "\0",
			_ => Root,
		};
		string path = @case switch
		{
			"blank-path" => " ",
			"no-extension" => "devices",
			"other-extension" => "devices.txt",
			_ => "devices.json",
		};
		string name = @case switch
		{
			"blank-name" => "",
			"name-with-space" => "my source",
			_ => "file",
		};
		DeviceInventoryFileOptions options = new() { Root = root, Path = path, Name = name };

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => new FileDeviceInventorySource(options));

		// Assert
		Assert.Equal("options", failure.ParamName);
		Assert.DoesNotContain("devices", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a missing options object is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithoutOptions_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new FileDeviceInventorySource(null!));
	}

	/// <summary>
	/// Verifies the range of each limit: the edges are accepted and one step outside is refused.
	/// </summary>
	/// <param name="limit">The limit: file, entries or field.</param>
	/// <param name="value">The value.</param>
	/// <param name="accepted">Whether the value is inside the range.</param>
	[Theory]
	[InlineData("file", 63, false)]
	[InlineData("file", 64, true)]
	[InlineData("file", 64 * 1024 * 1024, true)]
	[InlineData("file", 64 * 1024 * 1024 + 1, false)]
	[InlineData("entries", 0, false)]
	[InlineData("entries", 1, true)]
	[InlineData("entries", 1_000_000, true)]
	[InlineData("entries", 1_000_001, false)]
	[InlineData("field", 15, false)]
	[InlineData("field", 16, true)]
	[InlineData("field", 65_536, true)]
	[InlineData("field", 65_537, false)]
	public void Constructor_ChecksTheRangeOfEachLimit(string limit, int value, bool accepted)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(limit);
		DeviceInventoryFileOptions options = limit switch
		{
			"file" => new() { Root = Root, Path = "a.json", MaxFileBytes = value },
			"entries" => new() { Root = Root, Path = "a.json", MaxEntries = value },
			_ => new() { Root = Root, Path = "a.json", MaxFieldChars = value },
		};

		// Act
		Exception? failure = Record.Exception(() => new FileDeviceInventorySource(options));

		// Assert
		if (accepted)
		{
			Assert.Null(failure);
		}
		else
		{
			_ = Assert.IsType<ArgumentOutOfRangeException>(failure);
		}
	}

	#endregion

	#region Limits

	/// <summary>
	/// Verifies that a file over the size limit is refused before it is read, and that a file of exactly the limit is read.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAFileOverTheSizeLimit_IsRefused_AndOneAtTheLimitIsRead()
	{
		// Arrange
		string atTheLimit = """[{"name":"a","host":"h"}]""";
		_ = Write("limit.json", atTheLimit.PadRight(64));
		_ = Write("over.json", atTheLimit.PadRight(65));

		// Act
		List<DeviceInventoryEntry> read = await ReadAllAsync(NewSource("limit.json", maxFileBytes: 64), Ct);

		// Assert
		Assert.Equal(["a"], NamesOf(read));
		await AssertRefusedAsync<InvalidDataException>(NewSource("over.json", maxFileBytes: 64), FileDeviceInventorySource.FILE_TOO_LARGE_MESSAGE);
	}

	/// <summary>
	/// Verifies that more entries than the limit are refused and that exactly the limit is read.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithMoreEntriesThanTheLimit_IsRefused_AndExactlyTheLimitIsRead()
	{
		// Arrange
		_ = Write("three.json", """[{"name":"a","host":"h"},{"name":"b","host":"h"},{"name":"c","host":"h"}]""");
		_ = Write("two.json", """[{"name":"a","host":"h"},{"name":"b","host":"h"}]""");

		// Act
		List<DeviceInventoryEntry> read = await ReadAllAsync(NewSource("two.json", maxEntries: 2), Ct);

		// Assert
		Assert.Equal(["a", "b"], NamesOf(read));
		await AssertRefusedAsync<InvalidDataException>(NewSource("three.json", maxEntries: 2), FileDeviceInventorySource.TOO_MANY_ENTRIES_MESSAGE);
	}

	/// <summary>
	/// Verifies that a field longer than the limit is refused, in a name, in the name of an attribute and in the value of an attribute, and that a field of exactly the limit is read.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAFieldOverTheLimit_IsRefused_AndOneAtTheLimitIsRead()
	{
		// Arrange
		string at = new('x', 16);
		string over = new('x', 17);
		_ = Write("at.json", $$$"""[{"name":"{{{at}}}","host":"h","attributes":{"{{{at}}}":"{{{at}}}"}}]""");
		_ = Write("name.json", $$$"""[{"name":"{{{over}}}","host":"h"}]""");
		_ = Write("key.json", $$$"""[{"name":"a","host":"h","attributes":{"{{{over}}}":"v"}}]""");
		_ = Write("value.json", $$$"""[{"name":"a","host":"h","attributes":{"k":"{{{over}}}"}}]""");

		// Act
		List<DeviceInventoryEntry> read = await ReadAllAsync(NewSource("at.json", maxFieldChars: 16), Ct);

		// Assert
		Assert.Equal(at, Assert.Single(read).Name);
		string[] refused = ["name.json", "key.json", "value.json"];
		foreach (string file in refused)
		{
			await AssertRefusedAsync<InvalidDataException>(NewSource(file, maxFieldChars: 16), FileDeviceInventorySource.FIELD_TOO_LONG_MESSAGE, over);
		}
	}

	#endregion

	#region Whole file or nothing

	/// <summary>
	/// Verifies that a refused file yields no entry at all, even when the entries before the bad one are fine, and that the failure surfaces from the first step of the enumeration.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithABadEntryAfterGoodOnes_YieldsNothing()
	{
		// Arrange
		_ = Write("partial.json", """[{"name":"a","host":"h"},{"name":"b","host":"h"},{"name":"c"}]""");
		int seen = 0;

		// Act
		InvalidDataException failure = await Assert.ThrowsAsync<InvalidDataException>(async () =>
		{
			await foreach (DeviceInventoryEntry entry in NewSource("partial.json").ListAsync(Ct))
			{
				seen += entry.Name.Length;
			}
		});

		// Assert
		Assert.Equal(0, seen);
		Assert.Equal(FileDeviceInventorySource.ENTRY_INVALID_MESSAGE, failure.Message);
	}

	/// <summary>
	/// Verifies that the file is read again on every call, so a source follows a file that is replaced.
	/// </summary>
	[Fact]
	public async Task ListAsync_ReadsTheFileOnEveryCall()
	{
		// Arrange
		FileDeviceInventorySource source = NewSource("fleet.json");
		_ = Write("fleet.json", VALID_JSON);
		List<DeviceInventoryEntry> first = await ReadAllAsync(source, Ct);
		_ = Write("fleet.json", """[{"name":"core-1","host":"10.1.0.1"}]""");

		// Act
		List<DeviceInventoryEntry> second = await ReadAllAsync(source, Ct);

		// Assert
		Assert.Equal(["edge-1", "edge-2"], NamesOf(first));
		Assert.Equal(["core-1"], NamesOf(second));
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Verifies that a token that is cancelled before the first step cancels the enumeration and reads nothing.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithACancelledToken_ThrowsOperationCanceled()
	{
		// Arrange
		_ = Write("fleet.json", VALID_JSON);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAllAsync(NewSource("fleet.json"), cancelled.Token));
	}

	/// <summary>
	/// Verifies that cancelling between two entries stops the enumeration at the next step, whether the token was given to the call or to the enumerator.
	/// </summary>
	[Fact]
	public async Task ListAsync_CancelledBetweenEntries_StopsAtTheNextStep()
	{
		// Arrange
		_ = Write("fleet.json", VALID_JSON);
		using CancellationTokenSource cts = new();
		List<string> seen = [];

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
		{
			await foreach (DeviceInventoryEntry entry in NewSource("fleet.json").ListAsync(CancellationToken.None).WithCancellation(cts.Token))
			{
				seen.Add(entry.Name);
				await cts.CancelAsync();
			}
		});

		// Assert
		Assert.Equal(["edge-1"], seen);
	}

	#endregion

	#region Confinement

	/// <summary>
	/// Verifies that a file that cannot be used inside the root is refused with one fixed text that names neither the root nor the file: a path that climbs out, an absolute path outside, a missing file, a directory, and a root that does not exist.
	/// </summary>
	/// <param name="case">The case.</param>
	[Theory]
	[InlineData("traversal")]
	[InlineData("absolute-outside")]
	[InlineData("sibling-prefix")]
	[InlineData("missing")]
	[InlineData("directory")]
	[InlineData("missing-root")]
	[InlineData("null-char")]
	public async Task ListAsync_WithAFileThatCannotBeUsedInsideTheRoot_IsRefusedWithFixedText(string @case)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(@case);
		_ = Write("fleet.json", VALID_JSON);
		_ = _temp.WriteFile("outside.json", _utf8.GetBytes(VALID_JSON));
		_ = _temp.WriteFile(Path.Combine("inventory-evil", "fleet.json"), _utf8.GetBytes(VALID_JSON));
		Directory.CreateDirectory(_temp.Combine("inventory", "folder.json"));
		FileDeviceInventorySource source = @case switch
		{
			"traversal" => NewSource("../outside.json"),
			"absolute-outside" => NewSource(_temp.Combine("outside.json")),
			"sibling-prefix" => NewSource(_temp.Combine("inventory-evil", "fleet.json")),
			"missing" => NewSource("absent.json"),
			"directory" => NewSource("folder.json"),
			"missing-root" => NewSource("fleet.json", root: _temp.Combine("no-such-root")),
			_ => NewSource("fleet\0.json"),
		};

		// Act and Assert
		await AssertRefusedAsync<IOException>(source, FileDeviceInventorySource.FILE_UNAVAILABLE_MESSAGE, "outside", "evil", "absent", "folder", "no-such-root");
	}

	/// <summary>
	/// Verifies that an absolute path inside the root and a path in a sub directory are read.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAnAbsoluteAndANestedPathInsideTheRoot_ReadsTheFile()
	{
		// Arrange
		string absolute = Write("fleet.json", VALID_JSON);
		_ = Write(Path.Combine("sub", "nested.json"), """[{"name":"nested-1","host":"h"}]""");

		// Act
		List<DeviceInventoryEntry> viaAbsolute = await ReadAllAsync(NewSource(absolute), Ct);
		List<DeviceInventoryEntry> viaNested = await ReadAllAsync(NewSource("sub/nested.json"), Ct);

		// Assert
		Assert.Equal(["edge-1", "edge-2"], NamesOf(viaAbsolute));
		Assert.Equal(["nested-1"], NamesOf(viaNested));
	}

	/// <summary>
	/// Verifies that a link inside the root that leads outside is refused, for a link to a file and for a link to a directory, and that the same link to a file inside the root is read.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithALinkOutOfTheRoot_IsRefused_AndALinkInsideTheRootIsRead()
	{
		// Arrange
		string outside = _temp.WriteFile("outside.json", _utf8.GetBytes(VALID_JSON));
		_ = _temp.WriteFile(Path.Combine("outside-dir", "fleet.json"), _utf8.GetBytes(VALID_JSON));
		_ = Write("real.json", """[{"name":"real-1","host":"h"}]""");
		Directory.CreateDirectory(Root);
		TempDirectory.CreateLinkOrSkip(Path.Combine(Root, "escape-file.json"), outside, directory: false);
		TempDirectory.CreateLinkOrSkip(Path.Combine(Root, "escape-dir"), _temp.Combine("outside-dir"), directory: true);
		TempDirectory.CreateLinkOrSkip(Path.Combine(Root, "inside.json"), Path.Combine(Root, "real.json"), directory: false);

		// Act
		List<DeviceInventoryEntry> inside = await ReadAllAsync(NewSource("inside.json"), Ct);

		// Assert
		Assert.Equal(["real-1"], NamesOf(inside));
		await AssertRefusedAsync<IOException>(NewSource("escape-file.json"), FileDeviceInventorySource.FILE_UNAVAILABLE_MESSAGE, "outside", "escape");
		await AssertRefusedAsync<IOException>(NewSource("escape-dir/fleet.json"), FileDeviceInventorySource.FILE_UNAVAILABLE_MESSAGE, "outside", "escape");
	}

	/// <summary>
	/// Verifies that a file another process holds open for exclusive use is refused with the same fixed text.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAFileThatCannotBeOpened_IsRefusedWithFixedText()
	{
		// Arrange
		string path = Write("busy.json", VALID_JSON);
		using FileStream holder = new(path, FileMode.Open, FileAccess.Read, FileShare.None);

		// Act and Assert
		await AssertRefusedAsync<IOException>(NewSource("busy.json"), FileDeviceInventorySource.FILE_UNAVAILABLE_MESSAGE, "busy");
	}

	/// <summary>
	/// Verifies that a file the process may not read is refused with the same fixed text.
	/// </summary>
	[Fact]
	[UnsupportedOSPlatform("windows")]
	public async Task ListAsync_WithAFileThatMayNotBeRead_IsRefusedWithFixedText()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "File modes are a Unix feature.");
		string path = Write("locked.json", VALID_JSON);
		File.SetUnixFileMode(path, UnixFileMode.None);
		try
		{
			Assert.SkipWhen(CanRead(path), "The process may read a file without permissions (it runs as a privileged user).");

			// Act and Assert
			await AssertRefusedAsync<IOException>(NewSource("locked.json"), FileDeviceInventorySource.FILE_UNAVAILABLE_MESSAGE, "locked");
		}
		finally
		{
			File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}
	}

	/// <summary>
	/// Verifies that a file that opens but cannot be read as a file is refused with the same fixed text as a file that cannot be opened, and not with the framework exception of the read: a named pipe inside the root
	/// opens once a writer is there and has no length, so the size cannot be taken from the open file.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 60_000)]
	[UnsupportedOSPlatform("windows")]
	public async Task ListAsync_WithANamedPipeInsideTheRoot_IsRefusedWithFixedText()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A named pipe in the file system is a Unix feature.");
		Directory.CreateDirectory(Root);
		string pipe = Path.Combine(Root, "pipe.json");
		ProcessStartInfo start = new("mkfifo") { UseShellExecute = false, RedirectStandardError = true };
		start.ArgumentList.Add(pipe);
		using (Process? mkfifo = Process.Start(start))
		{
			Assert.SkipWhen(mkfifo is null, "The mkfifo command is not available.");
			await mkfifo!.WaitForExitAsync(TestContext.Current.CancellationToken);
			Assert.SkipWhen(mkfifo.ExitCode != 0, "The mkfifo command could not create a named pipe here.");
		}

		// The writer end is opened from another thread, because opening a named pipe waits for the other end.
		Task writer = Task.Run(
			() =>
			{
				using FileStream end = new(pipe, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
			},
			TestContext.Current.CancellationToken);

		try
		{
			// Act and Assert
			await AssertRefusedAsync<IOException>(NewSource("pipe.json"), FileDeviceInventorySource.FILE_UNAVAILABLE_MESSAGE, "pipe");
		}
		finally
		{
			if (!writer.IsCompleted)
			{
				// The read side never opened the pipe: open it here, so that the writer is released and the test can end.
				using FileStream release = new(pipe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			}

			await writer;
		}
	}

	private static bool CanRead(string path)
	{
		try
		{
			using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}
	}

	#endregion
}
