// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Tar;
using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Ways an archive could write under another name, past a limit, through a link or as a partial result, beyond the plain cases of
/// <see cref="FileExtractTests"/>. Every refused archive leaves the file system as it was.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "Small fixtures built or read on the test thread.")]
public sealed class FileExtractSafetyTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("...")]
	[InlineData(".. /evil.txt")]
	[InlineData("sub/ . /evil.txt")]
	[InlineData("evil\n.txt")]
	[InlineData(".")]
	[InlineData("\\\\server\\share\\evil.txt")]
	public async Task Extract_AZipNameThatIsNotAllowed_Fails(string name)
		=> await FailsAsync("data.zip", HostileArchives.Zip("good.txt", name)).ConfigureAwait(true);

	// Windows drops a dot or space at the end of a name, which then is the place of another file
	[Theory]
	[InlineData("good.txt.")]
	[InlineData("good.txt ")]
	[InlineData("sub./evil.txt")]
	[InlineData("sub /evil.txt")]
	public async Task Extract_ANameThatEndsInADotOrSpace_FailsOnWindows(string name)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Such a name is a file of its own elsewhere.");
		await FailsAsync("data.zip", HostileArchives.Zip("good.txt", name)).ConfigureAwait(true);
	}

	// Deeper than any tree a workflow packs, and deep enough to make removing it expensive
	[Fact]
	public async Task Extract_ADeeplyNestedName_Fails()
		=> await FailsAsync("data.zip", HostileArchives.Zip(string.Concat(Enumerable.Repeat("d/", 200)) + "a")).ConfigureAwait(true);

	// One entry, but it makes three folders and a file
	[Fact]
	public async Task Extract_FoldersThatNamesImply_CountAsEntries()
		=> await FailsAsync("data.zip", HostileArchives.Zip("a/b/c/d"), options => options.MaxArchiveEntries = 3).ConfigureAwait(true);

	[Theory]
	[InlineData("a", "a")]
	[InlineData("a", "./a")]
	[InlineData("a", "a/b")]
	[InlineData("a/b", "a")]
	[InlineData("a/", "a")]
	public async Task Extract_TwoEntriesForOnePlace_Fails(string first, string second)
		=> await FailsAsync("data.zip", HostileArchives.Zip(first, second)).ConfigureAwait(true);

	// Character device, block device, pipe, socket and symbolic link
	[Theory]
	[InlineData(0x2000)]
	[InlineData(0x6000)]
	[InlineData(0x1000)]
	[InlineData(0xC000)]
	[InlineData(0xA000)]
	public async Task Extract_AZipSpecialFile_Fails(int type)
		=> await FailsAsync("data.zip", HostileArchives.Zip(("special", "x"u8.ToArray(), HostileArchives.UnixType(type)))).ConfigureAwait(true);

	// Without this the encrypted bytes of a stored entry would be written out as its content
	[Fact]
	public async Task Extract_AnEncryptedZipEntry_Fails()
		=> await FailsAsync("data.zip", HostileArchives.PatchZip(HostileArchives.Zip("a"), encrypted: true)).ConfigureAwait(true);

	// An entry that states less than it holds: the runtime stops at the stated size, so the limits still hold for what is written.
	// The checksum is that of the ten bytes, or the entry would be refused as damaged.
	[Fact]
	public async Task Extract_AZipThatStatesATooSmallSize_WritesNoMoreThanThat()
	{
		using FilesStepsHost host = new(options => options.MaxExtractedBytes = 1_000);
		string source = Path.Join(host.Root, "data.zip");
		byte[] zip = HostileArchives.PatchZip(HostileArchives.Zip(("zeros", new byte[100_000], 0)), size: 10, checksum: 0xE38A6876U);
		await File.WriteAllBytesAsync(source, zip, Token).ConfigureAwait(true);
		string destination = Path.Join(host.Root, "out");

		FileExtractResultV1 result = await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(10, result.ByteCount);
		Assert.Equal(10, new FileInfo(Path.Join(destination, "zeros")).Length);
	}

	[Fact]
	public async Task Extract_AZipThatStatesATooLargeSize_Fails()
		=> await FailsAsync("data.zip", HostileArchives.PatchZip(HostileArchives.Zip("a"), size: 1_000)).ConfigureAwait(true);

	// An entry without content costs no expanded bytes but still memory for its record, so the index itself is bounded
	[Fact]
	public async Task Extract_AZipWithAHugeIndex_FailsBeforeItIsRead()
	{
		byte[] zip = HostileArchives.Zip([.. Enumerable.Range(0, 8_000).Select(number => $"entry-{number}")]);

		StepFailureException failure = await FailsAsync("data.zip", zip, options => options.MaxArchiveEntries = 2).ConfigureAwait(true);

		Assert.Contains("index", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Extract_FilesLargerThanTheFileLimit_Fail()
		=> await FailsAsync(
			"data.zip",
			HostileArchives.Zip(("zeros", new byte[5_000], 0)),
			options => options.MaxFileBytes = 1_000).ConfigureAwait(true);

	// The runtime allocates what such a header states before it reads a byte of it, so 512 bytes could claim gigabytes
	[Theory]
	[InlineData('x', false)]
	[InlineData('g', false)]
	[InlineData('L', false)]
	[InlineData('K', false)]
	[InlineData('x', true)]
	public async Task Extract_ATarHeaderThatClaimsAHugeName_FailsWithoutAllocatingIt(char type, bool compressed)
	{
		byte[] tar = HostileArchives.TarHeader(type, 1_500_000_000);
		long before = GC.GetTotalAllocatedBytes();

		StepFailureException failure = await FailsAsync(compressed ? "data.tar.gz" : "data.tar", compressed ? HostileArchives.GZip(tar) : tar)
			.ConfigureAwait(true);

		Assert.Contains("claims", failure.Message, StringComparison.Ordinal);

		// Other tests run at the same time and allocate far less than this
		Assert.InRange(GC.GetTotalAllocatedBytes() - before, 0, 1_000_000_000);
	}

	// The other ways to write a size that the reader of the runtime accepts: after spaces, before other bytes and in binary
	[Theory]
	[InlineData(new byte[] { 0x20, 0x20, 0x34, 0x30, 0x30, 0x30, 0x30, 0x30, 0x30, 0x30, 0x30, 0 })]
	[InlineData(new byte[] { 0x34, 0x30, 0x30, 0x30, 0x30, 0x30, 0x30, 0x30, 0, 0x20, 0x39, 0x39 })]
	[InlineData(new byte[] { 0x80, 0, 0, 0, 0, 0, 0, 0, 0x40, 0, 0, 0 })]
	public async Task Extract_ATarHeaderThatWritesItsHugeSizeOddly_Fails(byte[] size)
	{
		StepFailureException failure = await FailsAsync("data.tar", HostileArchives.TarHeader('L', size)).ConfigureAwait(true);

		Assert.Contains("claims", failure.Message, StringComparison.Ordinal);
	}

	// A long name fills the blocks that follow its header; none of them is taken for a header that claims too much
	[Fact]
	public async Task Extract_ATarWithALongNameOfManyBlocks_Works()
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.tar");
		string name = string.Join('/', Enumerable.Repeat(new string('x', 200), 10));
		await File.WriteAllBytesAsync(source, HostileArchives.Tar(HostileArchives.TarFile(name, "one")), Token).ConfigureAwait(true);
		string destination = Path.Join(host.Root, "out");

		FileExtractResultV1 result = await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(1, result.EntryCount);
		Assert.Equal("one", await FilesStepsHost.TextAsync(Path.Join(destination, name)).ConfigureAwait(true));
	}

	// The file system refuses the name; the failure does not repeat it
	[Theory]
	[InlineData("data.zip")]
	[InlineData("data.tar")]
	public async Task Extract_ANameTooLongForTheFileSystem_Fails(string name)
	{
		string entry = new('n', 300);
		byte[] archive = name is "data.zip" ? HostileArchives.Zip(entry) : HostileArchives.Tar(HostileArchives.TarFile(entry));

		StepFailureException failure = await FailsAsync(name, archive).ConfigureAwait(true);

		Assert.DoesNotContain(entry, failure.Message, StringComparison.Ordinal);
	}

	// Global headers are no files, so only the bytes of the headers bound them
	[Fact]
	public async Task Extract_ATarThatIsMostlyHeaders_Fails()
	{
		TarEntry[] headers = [.. Enumerable.Range(0, 2_000).Select(_ => new PaxGlobalExtendedAttributesTarEntry([new("comment", "x")]))];

		await FailsAsync("data.tar", HostileArchives.Tar(headers), options => options.MaxArchiveEntries = 2).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(TarEntryType.ContiguousFile)]
	[InlineData(TarEntryType.SparseFile)]
	[InlineData(TarEntryType.TapeVolume)]
	public async Task Extract_AnotherKindOfTarEntry_Fails(TarEntryType type)
		=> await FailsAsync("data.tar", [.. HostileArchives.TarHeader((char)type, 0), .. new byte[1024]]).ConfigureAwait(true);

	// A reader that stops quietly at the cut would leave some of the files looking like all of them
	[Theory]
	[InlineData(1024)]
	[InlineData(1536)]
	[InlineData(2000)]
	[InlineData(4096)]
	public async Task Extract_ACutOffTar_Fails(int length)
	{
		byte[] tar = HostileArchives.Tar(HostileArchives.TarFile("a"), HostileArchives.TarFile("b"));

		await FailsAsync("data.tar", tar[..length]).ConfigureAwait(true);
		await FailsAsync("data.tar.gz", HostileArchives.GZip(tar[..length])).ConfigureAwait(true);
	}

	// Cut in the content, in the trailer and by one byte. The reader of the runtime reports none of these.
	[Theory]
	[InlineData(500)]
	[InlineData(8)]
	[InlineData(1)]
	public async Task Extract_ACutOffGZip_Fails(int missing)
	{
		byte[] content = new byte[4_000];
		RandomNumberGenerator.Fill(content);
		byte[] gzip = HostileArchives.GZip(content);

		await FailsAsync("data.gz", gzip[..^missing]).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("data.gz", "")]
	[InlineData("data.tar", "")]
	[InlineData("data.tar.gz", "")]
	[InlineData("data.gz", "this is not a gzip file at all")]
	[InlineData("data.tar", "this is not a tar file")]
	public async Task Extract_WhatIsEmptyOrSomethingElse_Fails(string name, string text)
		=> await FailsAsync(name, System.Text.Encoding.UTF8.GetBytes(text)).ConfigureAwait(true);

	[Fact]
	public async Task Extract_GZipOfSeveralMembers_WritesThemAll()
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.gz");
		await File.WriteAllBytesAsync(source, [.. HostileArchives.GZip("one"u8.ToArray()), .. HostileArchives.GZip("two"u8.ToArray())], Token).ConfigureAwait(true);
		string destination = Path.Join(host.Root, "data");

		await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal("onetwo", await FilesStepsHost.TextAsync(destination).ConfigureAwait(true));
	}

	// More than the readers take in one go
	[Fact]
	public async Task Extract_ALargerGZip_WritesAllOfIt()
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.gz");
		byte[] content = RandomNumberGenerator.GetBytes(300_000);
		await File.WriteAllBytesAsync(source, HostileArchives.GZip(content), Token).ConfigureAwait(true);
		string destination = Path.Join(host.Root, "data");

		FileExtractResultV1 result = await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(content.Length, result.ByteCount);
		Assert.Equal(content, await FilesStepsHost.BytesAsync(destination).ConfigureAwait(true));
	}

	// GNU tar stores "./" names, and git puts a global header first
	[Fact]
	public async Task Extract_ATarAsOtherToolsWriteIt_Works()
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.tar");
		byte[] tar = HostileArchives.Tar(
			new PaxGlobalExtendedAttributesTarEntry([new("comment", "0123456789")]),
			new PaxTarEntry(TarEntryType.Directory, "./"),
			new PaxTarEntry(TarEntryType.Directory, "./sub/"),
			HostileArchives.TarFile("./sub/a.txt", "one"),
			HostileArchives.TarFile(new string('n', 180), "two"));
		await File.WriteAllBytesAsync(source, tar, Token).ConfigureAwait(true);
		string destination = Path.Join(host.Root, "out");

		FileExtractResultV1 result = await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(2, result.EntryCount);
		Assert.Equal("one", await FilesStepsHost.TextAsync(Path.Join(destination, "sub", "a.txt")).ConfigureAwait(true));
		Assert.Equal("two", await FilesStepsHost.TextAsync(Path.Join(destination, new string('n', 180))).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("data.zip", FileArchiveFormat.Zip)]
	[InlineData("data.tar", FileArchiveFormat.Tar)]
	[InlineData("data.tar.gz", FileArchiveFormat.TarGz)]
	public async Task Extract_WhatArchiveWrote_GivesTheSameTree(string name, FileArchiveFormat format)
	{
		using FilesStepsHost host = new();
		string folder = Path.Join(host.Root, "data");
		FilesStepsHost.Put(folder, "sub/a.txt", "one");
		FilesStepsHost.Put(folder, "empty.txt", "");
		Directory.CreateDirectory(Path.Join(folder, "nothing"));
		string source = Path.Join(host.Root, name);
		await host.ArchiveAsync(format, source, false, folder).ConfigureAwait(true);
		string destination = Path.Join(host.Root, "out");

		FileExtractResultV1 result = await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(2, result.EntryCount);
		Assert.Equal("one", await FilesStepsHost.TextAsync(Path.Join(destination, "data", "sub", "a.txt")).ConfigureAwait(true));
		Assert.Equal("", await FilesStepsHost.TextAsync(Path.Join(destination, "data", "empty.txt")).ConfigureAwait(true));
		Assert.True(Directory.Exists(Path.Join(destination, "data", "nothing")));
	}

	[Fact]
	public async Task Extract_AnEmptyGZipThatArchiveWrote_GivesAnEmptyFile()
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "empty.gz");
		await host.ArchiveAsync(FileArchiveFormat.GZip, source, false, FilesStepsHost.Put(host.Root, "empty", "")).ConfigureAwait(true);
		string destination = Path.Join(host.Root, "out");

		FileExtractResultV1 result = await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(0, result.ByteCount);
		Assert.Empty(await FilesStepsHost.BytesAsync(destination).ConfigureAwait(true));
	}

	// An entry of the stated size may still be damaged, which only its CRC-32 shows
	[Fact]
	public async Task Extract_AZipEntryThatDoesNotMatchItsChecksum_Fails()
	{
		byte[] archive = HostileArchives.PatchZip(HostileArchives.Zip("a.txt"), checksum: 0x12345678U);

		StepFailureException failure = await FailsAsync("data.zip", archive).ConfigureAwait(true);

		Assert.Contains("checksum", failure.Message, StringComparison.Ordinal);
	}

	// The check value of CRC-32 for the nine digits, so that the step's own sum is held to the published one
	[Fact]
	public async Task Extract_AZipEntryWithTheKnownChecksum_IsWritten()
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.zip");
		byte[] archive = HostileArchives.PatchZip(HostileArchives.Zip(("a.txt", "123456789"u8.ToArray(), 0)), checksum: 0xCBF43926U);
		await File.WriteAllBytesAsync(source, archive, Token).ConfigureAwait(true);

		await host.ExtractAsync(source, Path.Join(host.Root, "out")).ConfigureAwait(true);

		Assert.Equal("123456789", await FilesStepsHost.TextAsync(Path.Join(host.Root, "out", "a.txt")).ConfigureAwait(true));
	}

	// Entry names are content of the archive, which failures and logs do not carry
	[Theory]
	[InlineData("folder-in-the-way")]
	[InlineData("file-in-the-way")]
	[InlineData("linked-file")]
	[InlineData("linked-outside")]
	public async Task Extract_ARefusedTarget_NamesTheDestinationAndNoEntry(string kind)
	{
		using FilesStepsHost host = new();
		string destination = Directory.CreateDirectory(Path.Join(host.Root, "out")).FullName;
		string entry = "entry-name-from-archive";
		string target = Path.Join(destination, entry);
		switch (kind)
		{
			case "folder-in-the-way":
				Directory.CreateDirectory(target);
				break;
			case "file-in-the-way":
				FilesStepsHost.Put(destination, entry);
				entry += "/a.txt";
				break;
			case "linked-file":
				FilesStepsHost.LinkFile(target, FilesStepsHost.Put(host.Root, "other.txt"));
				break;
			default:
				FilesStepsHost.LinkFile(target, Path.Join(host.Outside, "new.txt"));
				break;
		}

		StepFailureException failure = await FailsIntoAsync(host, HostileArchives.Zip(entry), destination).ConfigureAwait(true);

		Assert.Contains(destination, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("entry-name-from-archive", failure.ToString(), StringComparison.Ordinal);
	}

	// The first entry is fine on its own; nothing of it may reach the destination when a later target is refused
	[Fact]
	public async Task Extract_WhenOneTargetIsALink_WritesNothingAtAll()
	{
		using FilesStepsHost host = new();
		string destination = Directory.CreateDirectory(Path.Join(host.Root, "out")).FullName;
		FilesStepsHost.LinkFolder(Path.Join(destination, "sub"), host.Outside);

		await FailsIntoAsync(host, HostileArchives.Zip("first.txt", "new/b.txt", "sub/a.txt"), destination).ConfigureAwait(true);
	}

	// The link stays inside the root but not inside the destination
	[Theory]
	[InlineData("sub/a.txt")]
	[InlineData("sub")]
	public async Task Extract_ThroughALinkThatStaysInTheRoot_Fails(string entry)
	{
		using FilesStepsHost host = new();
		string destination = Directory.CreateDirectory(Path.Join(host.Root, "out")).FullName;
		string other = Directory.CreateDirectory(Path.Join(host.Root, "other")).FullName;
		FilesStepsHost.LinkFolder(Path.Join(destination, "sub"), other);

		await FailsIntoAsync(host, HostileArchives.Zip(entry), destination).ConfigureAwait(true);
	}

	[Fact]
	public async Task Extract_OntoALinkThatLeadsNowhere_Fails()
	{
		using FilesStepsHost host = new();
		string destination = Directory.CreateDirectory(Path.Join(host.Root, "out")).FullName;
		FilesStepsHost.LinkFile(Path.Join(destination, "a.txt"), Path.Join(host.Outside, "new.txt"));

		await FailsIntoAsync(host, HostileArchives.Zip("a.txt"), destination).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("taken", "taken/a.txt")]
	[InlineData("taken/a.txt", "taken")]
	public async Task Extract_WhereAFileAndAFolderCollide_WritesNothing(string existing, string entry)
	{
		using FilesStepsHost host = new();
		string destination = Path.Join(host.Root, "out");
		FilesStepsHost.Put(destination, existing);

		await FailsIntoAsync(host, HostileArchives.Zip("first.txt", entry), destination).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("data.zip")]
	[InlineData("data.gz")]
	public async Task Extract_IntoTheWrongKindOfDestination_Fails(string name)
	{
		using FilesStepsHost host = new();
		string destination = Path.Join(host.Root, "out");
		byte[] content;
		if (name is "data.zip")
		{
			File.WriteAllText(destination, "a file");
			content = HostileArchives.Zip("a.txt");
		}
		else
		{
			Directory.CreateDirectory(destination);
			content = HostileArchives.GZip("one"u8.ToArray());
		}

		await FailsIntoAsync(host, content, destination, name).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("data.zip")]
	[InlineData("data.gz")]
	public async Task Extract_BelowAFolderThatDoesNotExist_Fails(string name)
	{
		using FilesStepsHost host = new();
		byte[] content = name is "data.zip" ? HostileArchives.Zip("a.txt") : HostileArchives.GZip("one"u8.ToArray());

		await FailsIntoAsync(host, content, Path.Join(host.Root, "no", "out"), name).ConfigureAwait(true);
	}

	// The root is the one destination whose parent no step may touch
	[Fact]
	public async Task Extract_IntoTheRootItself_Works()
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.zip");
		await File.WriteAllBytesAsync(source, HostileArchives.Zip("a.txt"), Token).ConfigureAwait(true);

		await host.ExtractAsync(source, host.Root, overwrite: true).ConfigureAwait(true);

		Assert.Equal(["a.txt", "data.zip"], Directory.EnumerateFileSystemEntries(host.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task Extract_GivesNoPermissionThatTheArchiveDoesNotGive()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix permissions.");
#pragma warning disable CA1416 // Skipped on Windows above
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.zip");
		await File.WriteAllBytesAsync(source, HostileArchives.Zip("sub/a.txt"), Token).ConfigureAwait(true);
		File.SetUnixFileMode(source, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		string destination = Path.Join(host.Root, "out");

		await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Join(destination, "sub", "a.txt")));
#pragma warning restore CA1416
	}

	[Theory]
	[InlineData("data.zip")]
	[InlineData("data.gz")]
	public async Task Extract_OverAPrivateFile_KeepsItPrivate(string name)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix permissions.");
#pragma warning disable CA1416 // Skipped on Windows above
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, name);
		await File.WriteAllBytesAsync(source, name is "data.zip" ? HostileArchives.Zip("a.txt") : HostileArchives.GZip("evil"u8.ToArray()), Token)
			.ConfigureAwait(true);
		string destination = Path.Join(host.Root, "out");
		string existing = name is "data.zip" ? FilesStepsHost.Put(destination, "a.txt", "old") : FilesStepsHost.Put(host.Root, "out", "old");
		File.SetUnixFileMode(existing, UnixFileMode.UserRead | UnixFileMode.UserWrite);

		await host.ExtractAsync(source, destination, overwrite: true).ConfigureAwait(true);

		Assert.Equal("evil", await FilesStepsHost.TextAsync(existing).ConfigureAwait(true));
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(existing));
#pragma warning restore CA1416
	}

	private static async Task<StepFailureException> FailsAsync(string name, byte[] archive, Action<FileStepOptions>? configure = null)
	{
		using FilesStepsHost host = new(configure);
		return await FailsIntoAsync(host, archive, Path.Join(host.Root, "out"), name).ConfigureAwait(false);
	}

	// Neither the destination nor anything else changes, and no temporary output is left
	private static async Task<StepFailureException> FailsIntoAsync(FilesStepsHost host, byte[] archive, string destination, string name = "data.zip")
	{
		string source = Path.Join(host.Root, name);
		await File.WriteAllBytesAsync(source, archive, Token).ConfigureAwait(false);
		string[] before = host.Snapshot();

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => host.ExtractAsync(source, destination, overwrite: true))
			.ConfigureAwait(false);

		Assert.Equal(before, host.Snapshot());
		return failure;
	}
}
