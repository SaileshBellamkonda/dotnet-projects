// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// <c>Ftp/Download</c>. As <c>Sftp/Download</c>: a file appears complete or not at all, a folder or a root is never the target, and a
/// replaced file keeps its permission bits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "CA2213", Justification = "The stand-in holds nothing to release; the step disposes its session, which a test asserts.")]
public sealed class FtpStepsDownloadTests : IDisposable
{
	private readonly TemporaryFolder _folder = new();

	private readonly FakeFtpConnection _server = new FakeFtpConnection().File("/out/report.csv", "a,b,c");

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _folder.Dispose();

	[Fact]
	public async Task Download_ToALocalFile_WritesTheContent()
	{
		string local = _folder.PathOf("report.csv");
		using ServiceProvider provider = Services();

		FtpTransferResultV1 result = await provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", local) { ComputeSha256 = true }, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal("a,b,c", await File.ReadAllTextAsync(local, Token).ConfigureAwait(true));
		Assert.Equal(5, result.ByteCount);
		Assert.Equal(Convert.ToHexString(SHA256.HashData("a,b,c"u8)), result.Sha256);
		Assert.Null(result.ContentBase64);
		Assert.True(_server.Disposed);
	}

	[Fact]
	public async Task Download_Inline_ReturnsTheContentInBase64()
	{
		using ServiceProvider provider = Services();

		FtpTransferResultV1 result = await provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", ReturnInlineContent: true), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(Convert.ToBase64String("a,b,c"u8.ToArray()), result.ContentBase64);
		Assert.Null(result.LocalPath);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Download_ContentOverItsLimit_FailsAndLeavesNoFile(bool inline)
	{
		using ServiceProvider provider = Services(static options =>
		{
			options.MaxFileBytes = 4;
			options.MaxInlineBytes = 4;
		});

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", inline ? null : _folder.PathOf("report.csv"), inline), cancellationToken: Token))
			.ConfigureAwait(true);

		Assert.Empty(Directory.EnumerateFileSystemEntries(_folder.Root));
	}

	[Fact]
	public async Task Download_OntoAFileThatMayNotBeReplaced_KeepsIt()
	{
		string local = _folder.Write("report.csv", "old");
		using ServiceProvider provider = Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", local) { Overwrite = false }, cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("old", await File.ReadAllTextAsync(local, Token).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("")]
	[InlineData("sub")]
	public async Task Download_OntoARootOrAFolder_IsRefusedBeforeConnecting(string name)
	{
		_ = Directory.CreateDirectory(_folder.PathOf("sub"));
		string local = string.IsNullOrEmpty(name) ? _folder.Root : _folder.PathOf(name);
		using ServiceProvider provider = Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", local), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(_server.SignIns);
	}

	[Fact]
	public async Task Download_ALocalPathOutsideTheRoots_FailsBeforeConnecting()
	{
		using TemporaryFolder other = new();
		using ServiceProvider provider = Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", other.PathOf("report.csv")), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(_server.SignIns);
	}

	[Fact]
	public async Task Download_ReplacingAFile_KeepsItsPermissions()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no Unix permission bits.");
		string local = _folder.Write("report.csv", "old");
#pragma warning disable CA1416 // Skipped above on Windows
		UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		File.SetUnixFileMode(local, mode);
		using ServiceProvider provider = Services();

		_ = await provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", local), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(mode, File.GetUnixFileMode(local));
#pragma warning restore CA1416
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Download_WithoutExactlyOneTarget_FailsBeforeConnecting(bool both)
	{
		using ServiceProvider provider = Services();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", both ? _folder.PathOf("report.csv") : null, both), cancellationToken: Token))
			.ConfigureAwait(true);

		Assert.Contains("Exactly one", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.SignIns);
	}

	[Theory]
	[InlineData("/out", "is a folder")]
	[InlineData("/out/missing.csv", "no file")]
	public async Task Download_OfWhatIsNoFile_Fails(string path, string reason)
	{
		using ServiceProvider provider = Services();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, path, _folder.PathOf("report.csv")), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		Assert.Empty(Directory.EnumerateFileSystemEntries(_folder.Root));
	}

	[Fact]
	public async Task Download_OntoALinkThatLeadsToItself_FailsBeforeConnecting()
	{
		string local = _folder.PathOf("loop");
		try
		{
			_ = File.CreateSymbolicLink(local, local);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}
		using ServiceProvider provider = Services();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/out/report.csv", local), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("symlinks", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.SignIns);
	}

	private ServiceProvider Services(Action<FtpStepOptions>? change = null) => FtpStepsHost.Services(_server, options =>
	{
		options.AllowedRoots.Add(_folder.Root);
		change?.Invoke(options);
	});
}
