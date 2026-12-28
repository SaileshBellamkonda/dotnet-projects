// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Tar;
using System.IO.Compression;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Tests of <c>Files/Archive</c>. What was written is read back with the .NET readers of zip, tar and gzip. A file is stored under its name and a folder
/// under its name with its content below; links inside a folder are not followed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileArchiveTests
{
	[Theory]
	[InlineData(FileArchiveFormat.Zip)]
	[InlineData(FileArchiveFormat.Tar)]
	[InlineData(FileArchiveFormat.TarGz)]
	public async Task Archive_FilesAndFolders_CanBeReadBack(FileArchiveFormat format)
	{
		using FilesStepsHost host = new();
		string file = FilesStepsHost.Put(host.Root, "a.txt", "one");
		FilesStepsHost.Put(host.Root, Path.Join("data", "sub", "b.txt"), "two");
		string destination = Path.Join(host.Root, "out.bin");

		FileArchiveResultV1 result = await host.ArchiveAsync(format, destination, false, file, Path.Join(host.Root, "data")).ConfigureAwait(true);

		Assert.Equal(destination, result.Destination);
		Assert.Equal(2, result.EntryCount);
		Assert.Equal(new FileInfo(destination).Length, result.ByteCount);
		Assert.Equal(["a.txt=one", "data/sub/b.txt=two"], ReadEntries(destination, format));
	}

	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "A small fixture built or read on the test thread.")]
	[Fact]
	public async Task Archive_GZip_CompressesOneFile()
	{
		using FilesStepsHost host = new();
		string destination = Path.Join(host.Root, "a.txt.gz");

		FileArchiveResultV1 result = await host.ArchiveAsync(FileArchiveFormat.GZip, destination, false, FilesStepsHost.Put(host.Root, "a.txt", "one")).ConfigureAwait(true);

		Assert.Equal(1, result.EntryCount);
		using GZipStream stream = new(File.OpenRead(destination), CompressionMode.Decompress);
		using StreamReader reader = new(stream);
		Assert.Equal("one", reader.ReadToEnd());
	}

	[Theory]
	[InlineData("folder")]
	[InlineData("two")]
	public async Task Archive_GZip_OfMoreThanOneFile_Fails(string sources)
	{
		using FilesStepsHost host = new();
		string first = FilesStepsHost.Put(host.Root, Path.Join("data", "a.txt"));
		string[] paths = sources is "folder" ? [Path.Join(host.Root, "data")] : [first, FilesStepsHost.Put(host.Root, "b.txt")];
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ArchiveAsync(FileArchiveFormat.GZip, Path.Join(host.Root, "out.gz"), false, paths)).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
	}

	[Theory]
	[InlineData(FileArchiveFormat.Zip)]
	[InlineData(FileArchiveFormat.Tar)]
	public async Task Archive_OverAnExistingFile_NeedsOverwrite(FileArchiveFormat format)
	{
		using FilesStepsHost host = new();
		string file = FilesStepsHost.Put(host.Root, "a.txt", "one");
		string destination = FilesStepsHost.Put(host.Root, "out.bin", "old");

		await Assert.ThrowsAsync<StepFailureException>(() => host.ArchiveAsync(format, destination, false, file)).ConfigureAwait(true);
		Assert.Equal("old", await FilesStepsHost.TextAsync(destination).ConfigureAwait(true));

		await host.ArchiveAsync(format, destination, true, file).ConfigureAwait(true);
		await host.ArchiveAsync(format, destination, true, file).ConfigureAwait(true);

		Assert.Equal(["a.txt=one"], ReadEntries(destination, format));
	}

	[Theory]
	[InlineData(FileArchiveFormat.Zip)]
	[InlineData(FileArchiveFormat.Tar)]
	public async Task Archive_OfAFolder_LeavesOutWhatItsLinksLeadTo(FileArchiveFormat format)
	{
		using FilesStepsHost host = new();
		FilesStepsHost.Put(host.Outside, "secret.txt", "secret");
		string folder = Path.Join(host.Root, "data");
		FilesStepsHost.Put(folder, "a.txt", "one");
		FilesStepsHost.LinkFolder(Path.Join(folder, "link"), host.Outside);
		FilesStepsHost.LinkFile(Path.Join(folder, "secret"), Path.Join(host.Outside, "secret.txt"));
		string destination = Path.Join(host.Root, "out.bin");

		Exception? exception = await Record.ExceptionAsync(() => host.ArchiveAsync(format, destination, false, folder)).ConfigureAwait(true);

		// Refusing the folder is as good as leaving the links out
		Assert.True(exception is null or StepFailureException, exception?.ToString());
		if (exception is null)
		{
			Assert.Equal(["data/a.txt=one"], ReadEntries(destination, format));
		}
	}

	[Theory]
	[InlineData("entries")]
	[InlineData("bytes")]
	public async Task Archive_PastALimit_FailsAndLeavesNothing(string limit)
	{
		using FilesStepsHost host = new(options =>
		{
			if (limit is "entries")
			{
				options.MaxArchiveEntries = 2;
			}
			else
			{
				options.MaxFileBytes = 16;
			}
		});
		foreach (string name in new[] { "a", "b", "c" })
		{
			FilesStepsHost.Put(host.Root, Path.Join("data", name), "0123456789");
		}

		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.ArchiveAsync(FileArchiveFormat.Zip, Path.Join(host.Root, "out.zip"), false, Path.Join(host.Root, "data"))).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
	}

	[Theory]
	[InlineData("source")]
	[InlineData("destination")]
	[InlineData("readonly")]
	[InlineData("missing")]
	[InlineData("none")]
	public async Task Archive_WithAPathThatMayNotBeUsed_FailsAndWritesNothing(string wrong)
	{
		using FilesStepsHost host = new();
		string own = FilesStepsHost.Put(host.Root, "a.txt");
		string[] sources = wrong switch
		{
			"source" => [own, FilesStepsHost.Put(host.Outside, "secret.txt")],
			"missing" => [own, Path.Join(host.Root, "missing.txt")],
			"none" => [],
			_ => [own],
		};
		string destination = Path.Join(wrong switch { "destination" => host.Outside, "readonly" => host.ReadOnly, _ => host.Root }, "out.zip");
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ArchiveAsync(FileArchiveFormat.Zip, destination, false, sources)).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
	}

	// "name=text" for each file, in ordinal order; folder entries are left out
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "A small fixture built or read on the test thread.")]
	private static List<string> ReadEntries(string path, FileArchiveFormat format)
	{
		List<string> entries = [];
		using FileStream file = File.OpenRead(path);
		if (format == FileArchiveFormat.Zip)
		{
			using ZipArchive zip = new(file, ZipArchiveMode.Read);
			foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => !entry.FullName.EndsWith('/')))
			{
				using StreamReader reader = new(entry.Open());
				entries.Add($"{entry.FullName}={reader.ReadToEnd()}");
			}
		}
		else
		{
			using Stream content = format == FileArchiveFormat.TarGz ? new GZipStream(file, CompressionMode.Decompress) : file;
			using TarReader tar = new(content);
			while (tar.GetNextEntry() is { } entry)
			{
				if (entry.EntryType != TarEntryType.Directory)
				{
					using StreamReader reader = new(entry.DataStream ?? Stream.Null);
					entries.Add($"{entry.Name}={reader.ReadToEnd()}");
				}
			}
		}

		entries.Sort(StringComparer.Ordinal);
		return entries;
	}
}
