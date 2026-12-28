// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Ways a single file step could lose a file, widen who may read it or show its content: links, a second name for the same
/// place, permissions and failure messages.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileSafetyTests
{
	private const UnixFileMode PRIVATE = UnixFileMode.UserRead | UnixFileMode.UserWrite;

	// The source is removed by a move, so a link there would move or drop something other than the named file
	[Fact]
	public async Task Move_OfALink_Fails_AndKeepsTheLinkAndItsTarget()
	{
		using FilesStepsHost host = new();
		string target = FilesStepsHost.Put(host.Root, "a.txt");
		string link = FilesStepsHost.LinkFile(Path.Join(host.Root, "link"), target);

		await Assert.ThrowsAsync<StepFailureException>(() => host.MoveAsync(link, Path.Join(host.Root, "b.txt"))).ConfigureAwait(true);

		Assert.True(File.Exists(link));
		Assert.True(File.Exists(target));
		Assert.False(File.Exists(Path.Join(host.Root, "b.txt")));
	}

	// A root may itself be a link, which gives every file below it a second name. Removing "the source" would remove the only copy.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Move_ToTheSameFileUnderAnotherName_KeepsTheFile(bool overwrite)
	{
		string alias = string.Empty;
		using FilesStepsHost host = new(options =>
		{
			alias = Path.Join(Path.GetDirectoryName(options.AllowedRoots[0]), "alias");
			options.AllowedRoots.Add(FilesStepsHost.LinkFolder(alias, options.AllowedRoots[0]));
		});
		string source = FilesStepsHost.Put(host.Root, "a.txt");

		await Assert.ThrowsAsync<StepFailureException>(() => host.MoveAsync(source, Path.Join(alias, "a.txt"), overwrite)).ConfigureAwait(true);

		Assert.Equal("content", await FilesStepsHost.TextAsync(source).ConfigureAwait(true));
		Assert.Equal(["a.txt"], Directory.EnumerateFileSystemEntries(host.Root).Select(Path.GetFileName));
	}

	[Theory]
	[InlineData("write")]
	[InlineData("copy")]
	[InlineData("move")]
	public async Task AChange_ThroughALinkIntoAReadOnlyRoot_Fails(string operation)
	{
		using FilesStepsHost host = new();
		string locked = FilesStepsHost.Put(host.ReadOnly, "locked.txt", "locked");
		string link = FilesStepsHost.LinkFile(Path.Join(host.Root, "link"), locked);
		string own = FilesStepsHost.Put(host.Root, "own.txt", "own");

		await Assert.ThrowsAsync<StepFailureException>(() => operation switch
		{
			"write" => host.WriteAsync(link, "changed", overwrite: true),
			"copy" => host.CopyAsync(own, link, overwrite: true),
			_ => host.MoveAsync(own, link, overwrite: true),
		}).ConfigureAwait(true);

		Assert.Equal("locked", await FilesStepsHost.TextAsync(locked).ConfigureAwait(true));
		Assert.Equal("own", await FilesStepsHost.TextAsync(own).ConfigureAwait(true));
	}

	[Fact]
	public async Task Delete_ALinkThatLeadsNowhere_RemovesIt()
	{
		using FilesStepsHost host = new();
		string link = FilesStepsHost.LinkFile(Path.Join(host.Root, "link"), Path.Join(host.Outside, "missing"));

		Assert.True((await host.DeleteAsync(link).ConfigureAwait(true)).Deleted);

		Assert.Empty(Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Fact]
	public async Task Delete_AFolderThatHoldsAnotherAllowedRoot_Fails()
	{
		string nested = string.Empty;
		using FilesStepsHost host = new(options =>
		{
			nested = Path.Join(options.AllowedRoots[0], "folder", "nested");
			options.AllowedRoots.Add(nested);
		});
		string inner = FilesStepsHost.Put(nested, "a.txt");

		await Assert.ThrowsAsync<StepFailureException>(() => host.DeleteAsync(Path.Join(host.Root, "folder"), recursive: true)).ConfigureAwait(true);

		Assert.True(File.Exists(inner));
	}

	// The read-only root is configured through a link, so only its real place shows that the folder holds it
	[Fact]
	public async Task Delete_AFolderThatHoldsAReadOnlyRootUnderAnotherName_Fails()
	{
		using FilesStepsHost host = new(options =>
		{
			string folder = Directory.CreateDirectory(Path.Join(options.AllowedRoots[0], "folder", "locked")).Parent!.FullName;
			string alias = FilesStepsHost.LinkFolder(Path.Join(Path.GetDirectoryName(options.AllowedRoots[0]), "alias"), folder);
			options.ReadOnlyRoots.Add(Path.Join(alias, "locked"));
		});
		string inner = FilesStepsHost.Put(Path.Join(host.Root, "folder", "locked"), "a.txt");

		await Assert.ThrowsAsync<StepFailureException>(() => host.DeleteAsync(Path.Join(host.Root, "folder"), recursive: true)).ConfigureAwait(true);

		Assert.True(File.Exists(inner));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Transfer_KeepsThePermissionsOfTheSource(bool move)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		using FilesStepsHost host = new();
		string source = FilesStepsHost.Put(host.Root, "a.txt");
		string destination = Path.Join(host.Root, "b.txt");
		File.SetUnixFileMode(source, PRIVATE);

		await (move ? host.MoveAsync(source, destination) : host.CopyAsync(source, destination)).ConfigureAwait(true);

		Assert.Equal(PRIVATE, File.GetUnixFileMode(destination));
	}

	// A replaced file takes no permission that either the source or the file it replaces did not give
	[Theory]
	[InlineData(false, "644", "600", "600")]
	[InlineData(true, "644", "600", "600")]
	[InlineData(false, "600", "644", "600")]
	[InlineData(false, "640", "604", "600")]
	public async Task Transfer_OverAFile_GivesNoMoreThanBothAllowed(bool move, string source, string destination, string expected)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		using FilesStepsHost host = new();
		string from = FilesStepsHost.Put(host.Root, "a.txt");
		string to = FilesStepsHost.Put(host.Root, "b.txt", "old");
		File.SetUnixFileMode(from, (UnixFileMode)Convert.ToInt32(source, 8));
		File.SetUnixFileMode(to, (UnixFileMode)Convert.ToInt32(destination, 8));

		await (move ? host.MoveAsync(from, to, overwrite: true) : host.CopyAsync(from, to, overwrite: true)).ConfigureAwait(true);

		Assert.Equal((UnixFileMode)Convert.ToInt32(expected, 8), File.GetUnixFileMode(to));
		Assert.Equal("content", await FilesStepsHost.TextAsync(to).ConfigureAwait(true));
	}

	// The temporary file of a write lies beside its target, which for a root that is not there yet is outside every root
	[Theory]
	[InlineData("write")]
	[InlineData("copy")]
	public async Task AFileInPlaceOfARoot_Fails_AndWritesNothing(string operation)
	{
		using FilesStepsHost host = new(static options =>
			options.AllowedRoots.Add(Path.Join(Path.GetDirectoryName(options.AllowedRoots[0]), "missing")));
		string source = FilesStepsHost.Put(host.Root, "a.txt");
		string root = Path.Join(Path.GetDirectoryName(host.Root), "missing");
		string[] before = host.Snapshot();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => operation == "write" ? host.WriteAsync(root, "content") : (Task)host.CopyAsync(source, root)).ConfigureAwait(true);

		Assert.Contains("configured root", failure.Message, StringComparison.Ordinal);
		Assert.Equal(before, host.Snapshot());
	}

	// macOS takes both Unicode forms of a name for one folder, so a root is found under either
	[Fact]
	public async Task Delete_AFolderThatHoldsARootInAnotherUnicodeForm_Fails()
	{
		using FilesStepsHost host = new(static options =>
			options.ReadOnlyRoots.Add(Path.Join(options.AllowedRoots[0], "caf\u00e9", "locked")));
		string inner = FilesStepsHost.Put(Path.Join(host.Root, "cafe\u0301", "locked"), "a.txt");

		await Assert.ThrowsAsync<StepFailureException>(() => host.DeleteAsync(Path.Join(host.Root, "cafe\u0301"), recursive: true)).ConfigureAwait(true);

		Assert.True(File.Exists(inner));
	}

	[Fact]
	public async Task Write_OverAPrivateFile_KeepsItPrivate()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		using FilesStepsHost host = new();
		string path = FilesStepsHost.Put(host.Root, "a.txt", "old");
		File.SetUnixFileMode(path, PRIVATE);

		await host.WriteAsync(path, "new", overwrite: true).ConfigureAwait(true);

		Assert.Equal(PRIVATE, File.GetUnixFileMode(path));
	}

	// A step may run again after it succeeded
	[Fact]
	public async Task Write_OfWhatTheFileAlreadyHolds_SucceedsWithoutOverwrite()
	{
		using FilesStepsHost host = new();
		string path = Path.Join(host.Root, "a.txt");

		FileWriteResultV1 first = await host.WriteAsync(path, "abc").ConfigureAwait(true);
		FileWriteResultV1 second = await host.WriteAsync(path, "abc").ConfigureAwait(true);

		// The records compare a dictionary of the base result by reference, so the values are compared one by one
		Assert.Equal((first.Path, first.ByteCount, first.Sha256), (second.Path, second.ByteCount, second.Sha256));
	}

	[Fact]
	public async Task Write_OfTextThatIsNotUnicode_FailsAndWritesNothing()
	{
		using FilesStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.WriteAsync(Path.Join(host.Root, "a.txt"), "a\uD800b")).ConfigureAwait(true);

		Assert.Empty(Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Fact]
	public async Task Read_Text_LeavesOutAByteOrderMark()
	{
		using FilesStepsHost host = new();
		string path = Path.Join(host.Root, "a.txt");
		await File.WriteAllTextAsync(path, "abc", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), TestContext.Current.CancellationToken).ConfigureAwait(true);

		FileReadResultV1 result = await host.ReadAsync(path).ConfigureAwait(true);

		Assert.Equal("abc", result.Content);
		Assert.Equal(6, result.ByteCount);
	}

	[Theory]
	[InlineData("read")]
	[InlineData("write")]
	[InlineData("copy")]
	public async Task AFailure_HoldsNoContent(string operation)
	{
		const string MARKER = "s3cr3t-marker";
		using FilesStepsHost host = new();
		string path = Path.Join(host.Root, "a.bin");
		File.WriteAllBytes(path, [.. Encoding.UTF8.GetBytes(MARKER), 0xFF]);
		string other = FilesStepsHost.Put(host.Root, "b.txt", MARKER);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => operation switch
		{
			"read" => host.ReadAsync(path),
			"write" => host.WriteAsync(other, MARKER + "-new"),
			_ => host.CopyAsync(path, other),
		}).ConfigureAwait(true);

		Assert.DoesNotContain(MARKER, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, failure.FailureDetails?.ToString() ?? string.Empty, StringComparison.Ordinal);
	}

	[Fact]
	public async Task List_WithAPatternThatIsTooLong_Fails()
	{
		using FilesStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ListAsync(host.Root, new string('*', 1_025))).ConfigureAwait(true);
	}
}
