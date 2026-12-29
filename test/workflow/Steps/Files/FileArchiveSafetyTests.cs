// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Ways <c>Files/Archive</c> could pack itself, follow a link out, widen who may read a content, pass a limit or write an
/// entry that unpacks somewhere else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileArchiveSafetyTests
{
	[Theory]
	[InlineData(FileArchiveFormat.Zip, false)]
	[InlineData(FileArchiveFormat.Tar, true)]
	public async Task Archive_IntoItsOwnSource_Fails(FileArchiveFormat format, bool overwrite)
	{
		using FilesStepsHost host = new();
		string folder = Path.Join(host.Root, "data");
		FilesStepsHost.Put(folder, "a.txt", "one");
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.ArchiveAsync(format, Path.Join(folder, "out.bin"), overwrite, folder)).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
	}

	[Theory]
	[InlineData(FileArchiveFormat.Zip)]
	[InlineData(FileArchiveFormat.GZip)]
	public async Task Archive_OverItsOwnSource_Fails(FileArchiveFormat format)
	{
		using FilesStepsHost host = new();
		string source = FilesStepsHost.Put(host.Root, "a.txt", "one");

		await Assert.ThrowsAsync<StepFailureException>(() => host.ArchiveAsync(format, source, true, source)).ConfigureAwait(true);

		Assert.Equal("one", await FilesStepsHost.TextAsync(source).ConfigureAwait(true));
	}

	// The allowed root is configured a second time through a link, so the two paths share no prefix
	[Fact]
	public async Task Archive_IntoItsOwnSourceUnderAnotherName_Fails()
	{
		string alias = string.Empty;
		using FilesStepsHost host = new(options =>
		{
			alias = Path.Join(Path.GetDirectoryName(options.AllowedRoots[0]), "alias");
			options.AllowedRoots.Add(FilesStepsHost.LinkFolder(alias, options.AllowedRoots[0]));
		});
		string folder = Path.Join(host.Root, "data");
		FilesStepsHost.Put(folder, "a.txt", "one");
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.ArchiveAsync(FileArchiveFormat.Zip, Path.Join(alias, "data", "out.zip"), false, folder)).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
	}

	[Fact]
	public async Task Archive_OfALinkThatLeadsOut_Fails()
	{
		using FilesStepsHost host = new();
		string link = FilesStepsHost.LinkFile(Path.Join(host.Root, "link"), FilesStepsHost.Put(host.Outside, "secret.txt"));

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.ArchiveAsync(FileArchiveFormat.Zip, Path.Join(host.Root, "out.zip"), false, link)).ConfigureAwait(true);

		Assert.False(File.Exists(Path.Join(host.Root, "out.zip")));
	}

	// Both would be stored as "a.txt", and unpacking would keep only one of them
	[Fact]
	public async Task Archive_OfTwoSourcesWithOneName_Fails()
	{
		using FilesStepsHost host = new();
		string first = FilesStepsHost.Put(host.Root, "a.txt", "one");
		string second = FilesStepsHost.Put(host.Root, Path.Join("sub", "a.txt"), "two");

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.ArchiveAsync(FileArchiveFormat.Zip, Path.Join(host.Root, "out.zip"), false, first, second)).ConfigureAwait(true);

		Assert.False(File.Exists(Path.Join(host.Root, "out.zip")));
	}

	// Unix allows these in a name. Windows reads them as a separator or a drive, so an archive with them could unpack elsewhere there.
	[Theory]
	[InlineData("..\\..\\a.txt")]
	[InlineData("c:a.txt")]
	public async Task Archive_OfANameThatCannotBeUnpackedEverywhere_Fails(string name)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows does not allow such a name.");
		}

		using FilesStepsHost host = new();
		string folder = Path.Join(host.Root, "data");
		FilesStepsHost.Put(folder, name);

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.ArchiveAsync(FileArchiveFormat.Zip, Path.Join(host.Root, "out.zip"), false, folder)).ConfigureAwait(true);

		Assert.False(File.Exists(Path.Join(host.Root, "out.zip")));
	}

	// The sources fit the limit; what the archive adds to them does not
	[Theory]
	[InlineData(FileArchiveFormat.Zip)]
	[InlineData(FileArchiveFormat.Tar)]
	[InlineData(FileArchiveFormat.TarGz)]
	[InlineData(FileArchiveFormat.GZip)]
	public async Task Archive_ThatWouldBeLargerThanTheFileLimit_FailsAndLeavesNothing(FileArchiveFormat format)
	{
		using FilesStepsHost host = new(options => options.MaxFileBytes = 16);
		string source = FilesStepsHost.Put(host.Root, "a.txt", "0123456789");
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.ArchiveAsync(format, Path.Join(host.Root, "out.bin"), false, source)).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
	}

	[Theory]
	[InlineData(FileArchiveFormat.Zip)]
	[InlineData(FileArchiveFormat.TarGz)]
	public async Task Archive_KeepsAnEmptyFolder_AndCountsFilesOnly(FileArchiveFormat format)
	{
		using FilesStepsHost host = new();
		string folder = Path.Join(host.Root, "data");
		Directory.CreateDirectory(Path.Join(folder, "empty"));
		string destination = Path.Join(host.Root, "out.bin");

		FileArchiveResultV1 result = await host.ArchiveAsync(format, destination, false, folder).ConfigureAwait(true);

		Assert.Equal(0, result.EntryCount);
		string unpacked = Directory.CreateDirectory(Path.Join(host.Outside, "unpacked")).FullName;
		await UnpackAsync(destination, format, unpacked).ConfigureAwait(true);
		Assert.True(Directory.Exists(Path.Join(unpacked, "data", "empty")));
	}

	// A reader of gzip refuses a file of no bytes, so an empty source still needs a header and a trailer
	[Fact]
	public async Task Archive_GZip_OfAnEmptyFile_IsAGZipFile()
	{
		using FilesStepsHost host = new();
		string destination = Path.Join(host.Root, "a.gz");

		await host.ArchiveAsync(FileArchiveFormat.GZip, destination, false, FilesStepsHost.Put(host.Root, "a.txt", string.Empty)).ConfigureAwait(true);

		byte[] written = await FilesStepsHost.BytesAsync(destination).ConfigureAwait(true);
		Assert.True(written.Length >= 18);
		Assert.Equal([0x1F, 0x8B], written[..2]);
	}

	[Theory]
	[InlineData(FileArchiveFormat.Zip, false)]
	[InlineData(FileArchiveFormat.Tar, true)]
	public async Task Archive_OfAPrivateFile_IsPrivate(FileArchiveFormat format, bool throughAFolder)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		using FilesStepsHost host = new();
		string folder = Path.Join(host.Root, "data");
		string file = FilesStepsHost.Put(folder, "a.txt", "one");
		FilesStepsHost.Put(folder, "b.txt", "two");

		// Either the file or the folder above it keeps others out
		if (throughAFolder)
		{
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
		else
		{
			File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}

		string destination = Path.Join(host.Root, "out.bin");
		await host.ArchiveAsync(format, destination, false, folder).ConfigureAwait(true);

		Assert.Equal(
			(UnixFileMode)0,
			File.GetUnixFileMode(destination) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite));
	}

	private static async Task UnpackAsync(string archive, FileArchiveFormat format, string folder)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		if (format == FileArchiveFormat.Zip)
		{
			await ZipFile.ExtractToDirectoryAsync(archive, folder, cancellationToken).ConfigureAwait(true);
			return;
		}

		GZipStream content = new(File.OpenRead(archive), CompressionMode.Decompress);
		await using (content.ConfigureAwait(true))
		{
			await System.Formats.Tar.TarFile.ExtractToDirectoryAsync(content, folder, overwriteFiles: false, cancellationToken).ConfigureAwait(true);
		}
	}
}
