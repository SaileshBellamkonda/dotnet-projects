// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Tests of <c>Files/Extract</c> against hostile input built in the test. Names that leave the destination (zip slip), links, devices, too many
/// entries, expansion past the limit and links that already lie in the destination all fail, and a failure leaves no output.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileExtractTests
{
	[Theory]
	[InlineData("data.zip", FileArchiveFormat.Zip)]
	[InlineData("data.tar", FileArchiveFormat.Tar)]
	[InlineData("data.tar.gz", FileArchiveFormat.TarGz)]
	[InlineData("data.tgz", FileArchiveFormat.TarGz)]
	public async Task Extract_TakesTheFormatFromTheName_AndWritesTheFiles(string name, FileArchiveFormat format)
	{
		using FilesStepsHost host = new();
		string source = Build(host, name, format, ("a.txt", "one"), ("sub/b.txt", "two"));
		string destination = Path.Join(host.Root, "out");

		FileExtractResultV1 result = await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(destination, result.Destination);
		Assert.Equal(2, result.EntryCount);
		Assert.Equal(6, result.ByteCount);
		Assert.Equal("one", await FilesStepsHost.TextAsync(Path.Join(destination, "a.txt")).ConfigureAwait(true));
		Assert.Equal("two", await FilesStepsHost.TextAsync(Path.Join(destination, "sub", "b.txt")).ConfigureAwait(true));
	}

	[Fact]
	public async Task Extract_GZip_WritesTheDestinationFile()
	{
		using FilesStepsHost host = new();
		string source = BuildGZip(host, "a.txt.gz", "one"u8.ToArray());
		string destination = Path.Join(host.Root, "a.txt");

		FileExtractResultV1 result = await host.ExtractAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(1, result.EntryCount);
		Assert.Equal(3, result.ByteCount);
		Assert.Equal("one", await FilesStepsHost.TextAsync(destination).ConfigureAwait(true));
	}

	[Fact]
	public async Task Extract_UnknownNameWithoutAFormat_Fails()
	{
		using FilesStepsHost host = new();
		string source = Build(host, "data.bin", FileArchiveFormat.Zip, ("a.txt", "one"));

		await FailsWithoutOutputAsync(host, source, Path.Join(host.Root, "out")).ConfigureAwait(true);
	}

	[Fact]
	public async Task Extract_WhatIsNotOfTheFormat_Fails()
	{
		using FilesStepsHost host = new();
		string source = FilesStepsHost.Put(host.Root, "data.zip", "this is not a zip file");

		await FailsWithoutOutputAsync(host, source, Path.Join(host.Root, "out")).ConfigureAwait(true);
	}

	[Theory]
	[MemberData(nameof(HostileNames))]
	public async Task Extract_AnEntryNameThatIsNotAllowed_FailsAndLeavesNothing(FileArchiveFormat format, string entry)
	{
		using FilesStepsHost host = new();
		string source = Build(host, "data.bin", format, ("good.txt", "one"), (entry, "evil"));

		await FailsWithoutOutputAsync(host, source, Path.Join(host.Root, "out"), format).ConfigureAwait(true);
	}

	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "A small fixture built or read on the test thread.")]
	[Theory]
	[InlineData(TarEntryType.SymbolicLink)]
	[InlineData(TarEntryType.HardLink)]
	[InlineData(TarEntryType.CharacterDevice)]
	[InlineData(TarEntryType.BlockDevice)]
	[InlineData(TarEntryType.Fifo)]
	public async Task Extract_ATarLinkOrDevice_FailsAndLeavesNothing(TarEntryType type)
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.tar");
		using (TarWriter tar = new(File.Create(source)))
		{
			PaxTarEntry entry = new(type, "special");
			if (type is TarEntryType.SymbolicLink or TarEntryType.HardLink)
			{
				entry.LinkName = host.Outside;
			}

			tar.WriteEntry(entry);
		}

		await FailsWithoutOutputAsync(host, source, Path.Join(host.Root, "out")).ConfigureAwait(true);
	}

	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "A small fixture built or read on the test thread.")]
	[Fact]
	public async Task Extract_AZipLink_FailsAndLeavesNothing()
	{
		using FilesStepsHost host = new();
		string source = Path.Join(host.Root, "data.zip");
		using (ZipArchive zip = new(File.Create(source), ZipArchiveMode.Create))
		{
			ZipArchiveEntry entry = zip.CreateEntry("link");

			// The Unix mode of a symbolic link is in the upper half of the attributes
			entry.ExternalAttributes = unchecked((int)0xA1FF0000);
			using StreamWriter writer = new(entry.Open());
			writer.Write(host.Outside);
		}

		await FailsWithoutOutputAsync(host, source, Path.Join(host.Root, "out")).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(FileArchiveFormat.Zip)]
	[InlineData(FileArchiveFormat.Tar)]
	[InlineData(FileArchiveFormat.TarGz)]
	public async Task Extract_TooManyEntries_FailsAndLeavesNothing(FileArchiveFormat format)
	{
		using FilesStepsHost host = new(options => options.MaxArchiveEntries = 2);
		string source = Build(host, "data.bin", format, ("a", "1"), ("b", "2"), ("c", "3"));

		await FailsWithoutOutputAsync(host, source, Path.Join(host.Root, "out"), format).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(FileArchiveFormat.Zip)]
	[InlineData(FileArchiveFormat.Tar)]
	[InlineData(FileArchiveFormat.TarGz)]
	public async Task Extract_PastTheExpandedLimit_FailsAndLeavesNothing(FileArchiveFormat format)
	{
		using FilesStepsHost host = new(options => options.MaxExtractedBytes = 1_000);
		string text = new('a', 600);
		string source = Build(host, "data.bin", format, ("a", text), ("b", text));

		await FailsWithoutOutputAsync(host, source, Path.Join(host.Root, "out"), format).ConfigureAwait(true);
	}

	[Fact]
	public async Task Extract_AGZipBomb_FailsAndLeavesNothing()
	{
		using FilesStepsHost host = new(options => options.MaxExtractedBytes = 1_000);
		string source = BuildGZip(host, "zeros.gz", new byte[4 * 1_048_576]);

		await FailsWithoutOutputAsync(host, source, Path.Join(host.Root, "zeros")).ConfigureAwait(true);
	}

	[Fact]
	public async Task Extract_IntoAnExistingFolder_NeedsOverwrite_AndDeletesNothingElse()
	{
		using FilesStepsHost host = new();
		string source = Build(host, "data.zip", FileArchiveFormat.Zip, ("a.txt", "new"));
		string destination = Path.Join(host.Root, "out");
		string existing = FilesStepsHost.Put(destination, "a.txt", "old");
		string other = FilesStepsHost.Put(destination, "other.txt", "other");

		await Assert.ThrowsAsync<StepFailureException>(() => host.ExtractAsync(source, destination)).ConfigureAwait(true);
		Assert.Equal("old", await FilesStepsHost.TextAsync(existing).ConfigureAwait(true));

		await host.ExtractAsync(source, destination, overwrite: true).ConfigureAwait(true);
		await host.ExtractAsync(source, destination, overwrite: true).ConfigureAwait(true);

		Assert.Equal("new", await FilesStepsHost.TextAsync(existing).ConfigureAwait(true));
		Assert.Equal("other", await FilesStepsHost.TextAsync(other).ConfigureAwait(true));
	}

	[Fact]
	public async Task Extract_ThroughALinkedFolderInTheDestination_WritesNothingOutside()
	{
		using FilesStepsHost host = new();
		string source = Build(host, "data.zip", FileArchiveFormat.Zip, ("sub/a.txt", "evil"));
		string destination = Directory.CreateDirectory(Path.Join(host.Root, "out")).FullName;
		FilesStepsHost.LinkFolder(Path.Join(destination, "sub"), host.Outside);

		await Assert.ThrowsAsync<StepFailureException>(() => host.ExtractAsync(source, destination, overwrite: true)).ConfigureAwait(true);

		Assert.Empty(Directory.EnumerateFileSystemEntries(host.Outside));
	}

	[Fact]
	public async Task Extract_OntoALinkedFileInTheDestination_DoesNotChangeItsTarget()
	{
		using FilesStepsHost host = new();
		string source = Build(host, "data.zip", FileArchiveFormat.Zip, ("a.txt", "evil"));
		string destination = Directory.CreateDirectory(Path.Join(host.Root, "out")).FullName;
		string target = FilesStepsHost.Put(host.Outside, "a.txt", "kept");
		FilesStepsHost.LinkFile(Path.Join(destination, "a.txt"), target);

		await Assert.ThrowsAsync<StepFailureException>(() => host.ExtractAsync(source, destination, overwrite: true)).ConfigureAwait(true);

		Assert.Equal("kept", await FilesStepsHost.TextAsync(target).ConfigureAwait(true));
		Assert.Single(Directory.EnumerateFileSystemEntries(host.Outside));
	}

	[Fact]
	public async Task Extract_OverAReadOnlyRootInTheDestination_DoesNotChangeIt()
	{
		string locked = string.Empty;
		using FilesStepsHost host = new(options =>
		{
			locked = Path.Join(options.AllowedRoots[0], "out", "locked");
			options.ReadOnlyRoots.Add(locked);
		});
		string source = Build(host, "data.zip", FileArchiveFormat.Zip, ("locked/a.txt", "evil"));
		string kept = FilesStepsHost.Put(locked, "a.txt", "kept");

		await Assert.ThrowsAsync<StepFailureException>(() => host.ExtractAsync(source, Path.Join(host.Root, "out"), overwrite: true)).ConfigureAwait(true);

		Assert.Equal("kept", await FilesStepsHost.TextAsync(kept).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("source")]
	[InlineData("destination")]
	[InlineData("readonly")]
	public async Task Extract_WithAPathThatMayNotBeUsed_Fails(string wrong)
	{
		using FilesStepsHost host = new();
		string source = Build(host, "data.zip", FileArchiveFormat.Zip, ("a.txt", "one"));
		if (wrong is "source")
		{
			string outside = Path.Join(host.Outside, "data.zip");
			File.Copy(source, outside);
			source = outside;
		}

		string folder = wrong switch { "destination" => host.Outside, "readonly" => host.ReadOnly, _ => host.Root };

		await FailsWithoutOutputAsync(host, source, Path.Join(folder, "out")).ConfigureAwait(true);
	}

	public static TheoryData<FileArchiveFormat, string> HostileNames()
	{
		TheoryData<FileArchiveFormat, string> cases = [];
		foreach (FileArchiveFormat format in new[] { FileArchiveFormat.Zip, FileArchiveFormat.Tar })
		{
			foreach (string name in new[] { "../evil.txt", "sub/../../evil.txt", "sub/../evil.txt", "/evil.txt", "..\\evil.txt", "sub\\evil.txt", "C:/evil.txt", "C:evil.txt", "evil.txt:stream" })
			{
				cases.Add(format, name);
			}
		}

		return cases;
	}

	private static async Task FailsWithoutOutputAsync(FilesStepsHost host, string source, string destination, FileArchiveFormat? format = null)
	{
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ExtractAsync(source, destination, format)).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
	}

	// The writers of .NET keep an entry name as it is given, which a hostile archive needs
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "A small fixture built or read on the test thread.")]
	private static string Build(FilesStepsHost host, string name, FileArchiveFormat format, params (string Name, string Text)[] entries)
	{
		string path = Path.Join(host.Root, name);
		using FileStream file = File.Create(path);
		if (format == FileArchiveFormat.Zip)
		{
			using ZipArchive zip = new(file, ZipArchiveMode.Create);
			foreach ((string entryName, string text) in entries)
			{
				using StreamWriter writer = new(zip.CreateEntry(entryName).Open());
				writer.Write(text);
			}
		}
		else
		{
			using Stream content = format == FileArchiveFormat.TarGz ? new GZipStream(file, CompressionMode.Compress) : file;
			using TarWriter tar = new(content);
			foreach ((string entryName, string text) in entries)
			{
				using MemoryStream data = new(Encoding.UTF8.GetBytes(text));
				tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, entryName) { DataStream = data });
			}
		}

		return path;
	}

	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "A small fixture built or read on the test thread.")]
	private static string BuildGZip(FilesStepsHost host, string name, byte[] content)
	{
		string path = Path.Join(host.Root, name);
		using GZipStream gzip = new(File.Create(path), CompressionMode.Compress);
		gzip.Write(content);
		return path;
	}
}
