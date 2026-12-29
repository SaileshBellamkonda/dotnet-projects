// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary><c>Ftp/Upload</c>. The rules are those of <c>Sftp/Upload</c>, with the local paths below <see cref="FtpStepOptions.AllowedRoots"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "CA2213", Justification = "The stand-in holds nothing to release; the step disposes its session, which a test asserts.")]
public sealed class FtpStepsUploadTests : IDisposable
{
	private readonly TemporaryFolder _folder = new();

	private readonly FakeFtpConnection _server = new FakeFtpConnection().Folder("/in");

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _folder.Dispose();

	[Fact]
	public async Task Upload_ALocalFile_WritesItToTheServer()
	{
		string local = _folder.Write("report.csv", "a,b");
		using ServiceProvider provider = Services();

		FtpTransferResultV1 result = await provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/report.csv", local) { ComputeSha256 = true }, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal("a,b", _server.Text("/in/report.csv"));
		Assert.Equal(3, result.ByteCount);
		Assert.Equal(local, result.LocalPath);
		Assert.Equal(Convert.ToHexString(SHA256.HashData("a,b"u8)), result.Sha256);
		Assert.True(_server.Disposed);
	}

	[Fact]
	public async Task Upload_InlineContent_WritesTheDecodedBytes()
	{
		using ServiceProvider provider = Services();

		FtpTransferResultV1 result = await provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/note.txt", InlineContentBase64: "aGVsbG8="), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal("hello", _server.Text("/in/note.txt"));
		Assert.Equal(5, result.ByteCount);
		Assert.Null(result.LocalPath);
	}

	[Fact]
	public async Task Upload_OntoAFileThatMayNotBeReplaced_FailsAndKeepsIt()
	{
		_ = _server.File("/in/note.txt", "old");
		using ServiceProvider provider = Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/note.txt", InlineContentBase64: "aGVsbG8=", Overwrite: false), cancellationToken: Token))
			.ConfigureAwait(true);

		Assert.Equal("old", _server.Text("/in/note.txt"));
	}

	[Fact]
	public async Task Upload_WhenAskedTo_CreatesTheFoldersAbove()
	{
		using ServiceProvider provider = Services();

		_ = await provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/2026/03/note.txt", InlineContentBase64: "aGVsbG8=") { CreateRemoteDirectory = true },
			cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal("hello", _server.Text("/in/2026/03/note.txt"));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public async Task Upload_WithoutExactlyOneContent_FailsBeforeConnecting(bool local, bool inline)
	{
		string file = _folder.Write("report.csv", "a,b");
		using ServiceProvider provider = Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/report.csv", local ? file : null, inline ? "aGVsbG8=" : null), cancellationToken: Token))
			.ConfigureAwait(true);

		Assert.Empty(_server.SignIns);
	}

	[Theory]
	[InlineData("relative.csv")]
	[InlineData("outside")]
	[InlineData("escape")]
	public async Task Upload_ALocalPathOutsideTheRoots_FailsBeforeConnecting(string kind)
	{
		using TemporaryFolder other = new();
		string outside = other.Write("secret.txt", "private");
		string local = kind switch
		{
			"outside" => outside,
			"escape" => Path.Combine(_folder.Root, "..", Path.GetFileName(other.Root), "secret.txt"),
			_ => kind,
		};
		using ServiceProvider provider = Services();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/secret.txt", local), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(_server.SignIns);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Upload_ContentOverItsLimit_SendsNothing(bool inline)
	{
		string local = _folder.Write("big.bin", "123456789");
		using ServiceProvider provider = Services(static options =>
		{
			options.MaxFileBytes = 8;
			options.MaxInlineBytes = 4;
		});

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/big.bin", inline ? null : local, inline ? "aGVsbG8=" : null), cancellationToken: Token))
			.ConfigureAwait(true);

		Assert.False(_server.Holds("/in/big.bin"));
	}

	[Theory]
	[InlineData("", "required")]
	[InlineData("/in/a\tb", "control character")]
	public async Task Upload_ToAPathThatCannotBeSent_FailsBeforeConnecting(string path, string reason)
	{
		await AssertRefusedBeforeConnectingAsync(new FtpUploadRequestV1(FtpStepsHost.NAME, path, InlineContentBase64: "aGVsbG8="), reason)
			.ConfigureAwait(true);
	}

	[Fact]
	public async Task Upload_ToAPathThatIsTooLong_FailsBeforeConnecting()
	{
		await AssertRefusedBeforeConnectingAsync(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/" + new string('p', 4_096), InlineContentBase64: "aGVsbG8="), "longer than 4096")
			.ConfigureAwait(true);
	}

	[Theory]
	[InlineData("not base64!", 100, "not valid Base64")]
	[InlineData("aGVsbG8gaGVsbG8gaGVsbG8=", 4, "larger than 4 bytes")]
	public async Task Upload_InlineContentThatCannotBeTaken_FailsBeforeConnecting(string content, int limit, string reason)
	{
		await AssertRefusedBeforeConnectingAsync(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/note.txt", InlineContentBase64: content),
			reason,
			options => options.MaxInlineBytes = limit).ConfigureAwait(true);
	}

	[Fact]
	public async Task Upload_OfAFileThatIsNotThere_FailsBeforeConnecting()
	{
		await AssertRefusedBeforeConnectingAsync(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/report.csv", _folder.PathOf("missing.csv")), "no file at LocalPath").ConfigureAwait(true);
	}

	[Fact]
	public async Task Upload_OfALocalFileWithoutAnyAllowedRoot_SaysThatNoneIsConfigured()
	{
		string local = _folder.Write("report.csv", "a,b");

		await AssertRefusedBeforeConnectingAsync(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/report.csv", local), "no FtpStepOptions.AllowedRoots", static options => options.AllowedRoots.Clear())
			.ConfigureAwait(true);
	}

	[Fact]
	public async Task Upload_BelowAFileInPlaceOfAFolder_FailsAndSendsNothing()
	{
		_ = _server.File("/in/note.txt", "old");
		using ServiceProvider provider = Services();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/in/note.txt/below.txt", InlineContentBase64: "aGVsbG8=") { CreateRemoteDirectory = true },
			cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("'/in/note.txt' is not a folder", failure.Message, StringComparison.Ordinal);
		Assert.False(_server.Holds("/in/note.txt/below.txt"));
	}

	private async Task AssertRefusedBeforeConnectingAsync(FtpUploadRequestV1 request, string reason, Action<FtpStepOptions>? change = null)
	{
		using ServiceProvider provider = Services(change);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().UploadV1Async(request, cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
		Assert.Empty(_server.SignIns);
	}

	private ServiceProvider Services(Action<FtpStepOptions>? change = null) => FtpStepsHost.Services(_server, options =>
	{
		options.AllowedRoots.Add(_folder.Root);
		change?.Invoke(options);
	});
}
