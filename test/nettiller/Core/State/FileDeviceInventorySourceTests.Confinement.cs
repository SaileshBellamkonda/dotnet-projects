// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.Versioning;

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.State;

public sealed partial class FileDeviceInventorySourceTests
{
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
	/// Verifies that on Windows a file that another process holds without sharing it is refused with the same fixed text.
	/// </summary>
	[Fact]
	public async Task ListAsync_WithAFileThatIsNotShared_IsRefusedWithFixedText()
	{
		// Arrange
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Sharing modes keep readers out on Windows only.");
		string path = Write("locked.json", VALID_JSON);
		using FileStream holder = new(path, FileMode.Open, FileAccess.Read, FileShare.None);

		// Act and Assert
		await AssertRefusedAsync<IOException>(NewSource("locked.json"), FileDeviceInventorySource.FILE_UNAVAILABLE_MESSAGE, "locked");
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
