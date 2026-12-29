// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Files;

/// <summary>
/// Tests of <c>Files/Copy</c> and <c>Files/Move</c>. A step may run again after it succeeded, so a destination that already holds the content is a
/// success that writes nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferTests
{
	[Fact]
	public async Task Copy_KeepsTheSource_AndARepeatIsAlreadyDone()
	{
		using FilesStepsHost host = new();
		string source = FilesStepsHost.Put(host.Root, "a.txt");
		string destination = Path.Join(host.Root, "b.txt");

		FileTransferResultV1 first = await host.CopyAsync(source, destination).ConfigureAwait(true);
		FileTransferResultV1 second = await host.CopyAsync(source, destination).ConfigureAwait(true);

		Assert.Equal(destination, first.Destination);
		Assert.False(first.AlreadyDone);
		Assert.True(second.AlreadyDone);
		Assert.Equal("content", await FilesStepsHost.TextAsync(source).ConfigureAwait(true));
		Assert.Equal("content", await FilesStepsHost.TextAsync(destination).ConfigureAwait(true));
	}

	[Fact]
	public async Task Move_RemovesTheSource_AndARepeatIsAlreadyDone()
	{
		using FilesStepsHost host = new();
		string source = FilesStepsHost.Put(host.Root, "a.txt");
		string destination = Path.Join(host.Root, "b.txt");

		FileTransferResultV1 first = await host.MoveAsync(source, destination).ConfigureAwait(true);
		FileTransferResultV1 second = await host.MoveAsync(source, destination).ConfigureAwait(true);

		Assert.False(first.AlreadyDone);
		Assert.True(second.AlreadyDone);
		Assert.False(File.Exists(source));
		Assert.Equal("content", await FilesStepsHost.TextAsync(destination).ConfigureAwait(true));
	}

	[Fact]
	public async Task Move_ToADestinationWithTheSameContent_RemovesTheSource()
	{
		using FilesStepsHost host = new();
		string source = FilesStepsHost.Put(host.Root, "a.txt");
		string destination = FilesStepsHost.Put(host.Root, "b.txt");

		FileTransferResultV1 result = await host.MoveAsync(source, destination).ConfigureAwait(true);

		Assert.True(result.AlreadyDone);
		Assert.False(File.Exists(source));
		Assert.Equal("content", await FilesStepsHost.TextAsync(destination).ConfigureAwait(true));
	}

	// The destination holds the content here too, and removing the source would lose the file
	[Fact]
	public async Task Move_OntoItself_KeepsTheFile()
	{
		using FilesStepsHost host = new();
		string source = FilesStepsHost.Put(host.Root, "a.txt");

		Exception? exception = await Record.ExceptionAsync(() => host.MoveAsync(source, source, overwrite: true)).ConfigureAwait(true);

		Assert.True(exception is null or StepFailureException, exception?.ToString());
		Assert.Equal("content", await FilesStepsHost.TextAsync(source).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Transfer_OverOtherContent_NeedsOverwrite(bool move)
	{
		using FilesStepsHost host = new();
		string source = FilesStepsHost.Put(host.Root, "a.txt", "new");
		string destination = FilesStepsHost.Put(host.Root, "b.txt", "old");

		await Assert.ThrowsAsync<StepFailureException>(() => TransferAsync(host, move, source, destination, overwrite: false)).ConfigureAwait(true);
		Assert.Equal("new", await FilesStepsHost.TextAsync(source).ConfigureAwait(true));
		Assert.Equal("old", await FilesStepsHost.TextAsync(destination).ConfigureAwait(true));

		FileTransferResultV1 result = await TransferAsync(host, move, source, destination, overwrite: true).ConfigureAwait(true);

		Assert.False(result.AlreadyDone);
		Assert.Equal("new", await FilesStepsHost.TextAsync(destination).ConfigureAwait(true));
		Assert.Equal(!move, File.Exists(source));
	}

	[Theory]
	[InlineData(false, "missing.txt")]
	[InlineData(true, "missing.txt")]
	[InlineData(false, "folder")]
	[InlineData(true, "folder")]
	public async Task Transfer_OfWhatIsNotAFile_Fails(bool move, string name)
	{
		using FilesStepsHost host = new();
		FilesStepsHost.Put(host.Root, Path.Join("folder", "inner.txt"));

		await Assert.ThrowsAsync<StepFailureException>(
			() => TransferAsync(host, move, Path.Join(host.Root, name), Path.Join(host.Root, "b.txt"), overwrite: false)).ConfigureAwait(true);

		Assert.False(File.Exists(Path.Join(host.Root, "b.txt")));
		Assert.True(File.Exists(Path.Join(host.Root, "folder", "inner.txt")));
	}

	[Fact]
	public async Task Copy_PastTheFileLimit_FailsAndLeavesNoFile()
	{
		using FilesStepsHost host = new(options => options.MaxFileBytes = 4);
		string source = FilesStepsHost.Put(host.Root, "a.txt", "12345");
		string[] before = host.Snapshot();

		await Assert.ThrowsAsync<StepFailureException>(() => host.CopyAsync(source, Path.Join(host.Root, "b.txt"))).ConfigureAwait(true);

		Assert.Equal(before, host.Snapshot());
	}

	private static Task<FileTransferResultV1> TransferAsync(FilesStepsHost host, bool move, string source, string destination, bool overwrite)
		=> move ? host.MoveAsync(source, destination, overwrite) : host.CopyAsync(source, destination, overwrite);
}
