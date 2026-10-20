// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Tests <see cref="SftpLocalFileWriter"/>: a download lands in a temporary file next to the target and replaces
/// the target only after it succeeded.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpLocalFileWriterTests : IDisposable
{
	private readonly string _directory = Directory.CreateTempSubdirectory("sftp-writer-").FullName;

	[Fact]
	public async Task WriteAsync_Succeeds_WritesTargetAndLeavesNoTemporaryFile()
	{
		string target = Path.Combine(_directory, "out.txt");

		long bytes = await SftpLocalFileWriter.WriteAsync(target, overwrite: true, WriteAsync("hello")).ConfigureAwait(true);

		Assert.Equal(5, bytes);
		Assert.Equal("hello", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal([target], Directory.GetFileSystemEntries(_directory));
	}

	[Fact]
	public async Task WriteAsync_OverwriteSucceeds_ReplacesExistingTarget()
	{
		string target = Path.Combine(_directory, "out.txt");
		await File.WriteAllTextAsync(target, "old content", TestContext.Current.CancellationToken).ConfigureAwait(true);

		await SftpLocalFileWriter.WriteAsync(target, overwrite: true, WriteAsync("new")).ConfigureAwait(true);

		Assert.Equal("new", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal([target], Directory.GetFileSystemEntries(_directory));
	}

	[Fact]
	public async Task WriteAsync_FailsMidTransfer_KeepsExistingTargetAndLeavesNoTemporaryFile()
	{
		string target = Path.Combine(_directory, "out.txt");
		await File.WriteAllTextAsync(target, "precious", TestContext.Current.CancellationToken).ConfigureAwait(true);

		await Assert.ThrowsAsync<IOException>(() => SftpLocalFileWriter.WriteAsync(
			target,
			overwrite: true,
			async stream =>
			{
				await stream.WriteAsync("partial"u8.ToArray(), TestContext.Current.CancellationToken).ConfigureAwait(false);
				await stream.FlushAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
				throw new IOException("connection lost");
			})).ConfigureAwait(true);

		Assert.Equal("precious", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal([target], Directory.GetFileSystemEntries(_directory));
	}

	[Fact]
	public async Task WriteAsync_FailsMidTransferWithNoTarget_CreatesNothing()
	{
		string target = Path.Combine(_directory, "out.txt");

		await Assert.ThrowsAsync<IOException>(() => SftpLocalFileWriter.WriteAsync(
			target,
			overwrite: false,
			async stream =>
			{
				await stream.WriteAsync("partial"u8.ToArray(), TestContext.Current.CancellationToken).ConfigureAwait(false);
				throw new IOException("connection lost");
			})).ConfigureAwait(true);

		Assert.Empty(Directory.GetFileSystemEntries(_directory));
	}

	[Fact]
	public async Task WriteAsync_NoOverwriteAndTargetExists_FailsWithoutTouchingTarget()
	{
		string target = Path.Combine(_directory, "out.txt");
		await File.WriteAllTextAsync(target, "precious", TestContext.Current.CancellationToken).ConfigureAwait(true);

		await Assert.ThrowsAsync<IOException>(() => SftpLocalFileWriter.WriteAsync(target, overwrite: false, WriteAsync("new"))).ConfigureAwait(true);

		Assert.Equal("precious", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal([target], Directory.GetFileSystemEntries(_directory));
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Directory.Delete(_directory, recursive: true);
		GC.SuppressFinalize(this);
	}

	private static Func<Stream, Task> WriteAsync(string content)
		=> stream => stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(content), TestContext.Current.CancellationToken).AsTask();
}
