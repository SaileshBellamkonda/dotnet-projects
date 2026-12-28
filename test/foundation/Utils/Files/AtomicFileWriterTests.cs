// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>
/// Tests <see cref="AtomicFileWriter"/>: the content lands in a temporary file next to the target and replaces the target
/// only after the write succeeded.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AtomicFileWriterTests : IDisposable
{
	private readonly string _directory = Directory.CreateTempSubdirectory("atomic-writer-").FullName;
	private readonly string _target;

	/// <summary>Initializes a new instance of the <see cref="AtomicFileWriterTests"/> class.</summary>
	public AtomicFileWriterTests() => _target = Path.Combine(_directory, "out.txt");

	/// <summary>Verifies that a successful write creates the target and leaves nothing else.</summary>
	[Fact]
	public async Task WriteAsync_Succeeds_WritesTargetAndLeavesNoTemporaryFile()
	{
		long bytes = await AtomicFileWriter.WriteAsync(_target, overwrite: false, Content("hello"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(5, bytes);
		Assert.Equal("hello", await ReadTargetAsync().ConfigureAwait(true));
		Assert.Equal([_target], Directory.GetFileSystemEntries(_directory));
	}

	/// <summary>Verifies that an existing target is replaced when that is asked for.</summary>
	[Fact]
	public async Task WriteAsync_Overwrite_ReplacesTheTarget()
	{
		await File.WriteAllTextAsync(_target, "old content", TestContext.Current.CancellationToken).ConfigureAwait(true);

		await AtomicFileWriter.WriteAsync(_target, overwrite: true, Content("new"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("new", await ReadTargetAsync().ConfigureAwait(true));
		Assert.Equal([_target], Directory.GetFileSystemEntries(_directory));
	}

	/// <summary>Verifies that a failed write keeps the old target and removes the temporary file.</summary>
	[Fact]
	public async Task WriteAsync_WriteFails_KeepsTheTarget()
	{
		await File.WriteAllTextAsync(_target, "precious", TestContext.Current.CancellationToken).ConfigureAwait(true);

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => AtomicFileWriter.WriteAsync(_target, overwrite: true, FailAfterPartialContent, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal("precious", await ReadTargetAsync().ConfigureAwait(true));
		Assert.Equal([_target], Directory.GetFileSystemEntries(_directory));
	}

	/// <summary>Verifies that a failed write of a new file creates nothing.</summary>
	[Fact]
	public async Task WriteAsync_WriteFailsWithNoTarget_CreatesNothing()
	{
		await Assert.ThrowsAsync<InvalidOperationException>(
			() => AtomicFileWriter.WriteAsync(_target, overwrite: false, FailAfterPartialContent, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(Directory.GetFileSystemEntries(_directory));
	}

	/// <summary>Verifies that without overwrite an existing target fails the call before anything is written.</summary>
	[Fact]
	public async Task WriteAsync_TargetExistsWithoutOverwrite_FailsWithoutWriting()
	{
		await File.WriteAllTextAsync(_target, "precious", TestContext.Current.CancellationToken).ConfigureAwait(true);
		bool written = false;

		await Assert.ThrowsAsync<IOException>(() => AtomicFileWriter.WriteAsync(
			_target,
			overwrite: false,
			(_, _) =>
			{
				written = true;
				return Task.CompletedTask;
			},
			TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.False(written);
		Assert.Equal("precious", await ReadTargetAsync().ConfigureAwait(true));
		Assert.Equal([_target], Directory.GetFileSystemEntries(_directory));
	}

	/// <summary>Verifies that without overwrite a target that appears during the write is not replaced.</summary>
	[Fact]
	public async Task WriteAsync_TargetAppearsDuringTheWrite_IsNotReplaced()
	{
		await Assert.ThrowsAsync<IOException>(() => AtomicFileWriter.WriteAsync(
			_target,
			overwrite: false,
			async (stream, cancellationToken) =>
			{
				await File.WriteAllTextAsync(_target, "theirs", cancellationToken).ConfigureAwait(false);
				await stream.WriteAsync("mine"u8.ToArray(), cancellationToken).ConfigureAwait(false);
			},
			TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal("theirs", await ReadTargetAsync().ConfigureAwait(true));
		Assert.Equal([_target], Directory.GetFileSystemEntries(_directory));
	}

	/// <summary>Verifies that a cancellation during the write reaches the delegate and leaves nothing behind.</summary>
	[Fact]
	public async Task WriteAsync_CanceledDuringTheWrite_CreatesNothing()
	{
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AtomicFileWriter.WriteAsync(
			_target,
			overwrite: true,
			async (stream, cancellationToken) =>
			{
				await source.CancelAsync().ConfigureAwait(false);
				await stream.WriteAsync("content"u8.ToArray(), cancellationToken).ConfigureAwait(false);
			},
			source.Token)).ConfigureAwait(true);

		Assert.Empty(Directory.GetFileSystemEntries(_directory));
	}

	/// <summary>Verifies that a call that is already canceled writes nothing at all.</summary>
	[Fact]
	public async Task WriteAsync_AlreadyCanceled_DoesNotCallTheDelegate()
	{
		bool written = false;

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AtomicFileWriter.WriteAsync(
			_target,
			overwrite: true,
			(_, _) =>
			{
				written = true;
				return Task.CompletedTask;
			},
			new CancellationToken(canceled: true))).ConfigureAwait(true);

		Assert.False(written);
		Assert.Empty(Directory.GetFileSystemEntries(_directory));
	}

	/// <summary>Verifies that a link at the target path is replaced and what it points to stays untouched.</summary>
	[Fact]
	public async Task WriteAsync_TargetIsALink_ReplacesTheLink()
	{
		string pointedAt = Path.Combine(_directory, "other.txt");
		await File.WriteAllTextAsync(pointedAt, "untouched", TestContext.Current.CancellationToken).ConfigureAwait(true);
		try
		{
			File.CreateSymbolicLink(_target, pointedAt);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		await AtomicFileWriter.WriteAsync(_target, overwrite: true, Content("new"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(new FileInfo(_target).LinkTarget);
		Assert.Equal("untouched", await File.ReadAllTextAsync(pointedAt, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>
	/// Verifies that nobody else can open the temporary file while it is written, and that the finished file gets the
	/// permissions that any new file gets here.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WhileWriting_TheTemporaryFileIsPrivate()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		string reference = Path.Combine(_directory, "reference");
		await File.WriteAllTextAsync(reference, "", TestContext.Current.CancellationToken).ConfigureAwait(true);
		UnixFileMode writing = default;

		await AtomicFileWriter.WriteAsync(
			_target,
			overwrite: false,
			(stream, _) =>
			{
#pragma warning disable CA1416 // Skipped on Windows above
				writing = File.GetUnixFileMode(((FileStream)stream).SafeFileHandle);
#pragma warning restore CA1416
				return Task.CompletedTask;
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, writing);
		Assert.Equal(File.GetUnixFileMode(reference), File.GetUnixFileMode(_target));
	}

	/// <summary>Verifies that chosen permissions are asked with those of a new file and set on the finished file.</summary>
	[Fact]
	public async Task WriteAsync_ChosenPermissions_AreSetOnTheFinishedFile()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		string reference = Path.Combine(_directory, "reference");
		await File.WriteAllTextAsync(reference, "", TestContext.Current.CancellationToken).ConfigureAwait(true);
		UnixFileMode asked = default;

		await AtomicFileWriter.WriteAsync(
			_target,
			overwrite: false,
			newFile =>
			{
				asked = newFile;
				return UnixFileMode.UserRead | UnixFileMode.GroupRead;
			},
			Content("hello"),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(File.GetUnixFileMode(reference), asked);
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.GroupRead, File.GetUnixFileMode(_target));
		Assert.Equal("hello", await ReadTargetAsync().ConfigureAwait(true));
	}

	/// <inheritdoc/>
	public void Dispose() => Directory.Delete(_directory, recursive: true);

	private static Func<Stream, CancellationToken, Task> Content(string content)
		=> (stream, cancellationToken) => stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(content), cancellationToken).AsTask();

	private static async Task FailAfterPartialContent(Stream stream, CancellationToken cancellationToken)
	{
		await stream.WriteAsync("partial"u8.ToArray(), cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
		throw new InvalidOperationException("the source failed");
	}

	private Task<string> ReadTargetAsync() => File.ReadAllTextAsync(_target, TestContext.Current.CancellationToken);
}
