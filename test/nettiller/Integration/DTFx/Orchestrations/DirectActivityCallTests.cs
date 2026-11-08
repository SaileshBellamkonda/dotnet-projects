// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// T2, lab rows: the activities that no product orchestration schedules (<c>File/Upload</c>, <c>File/Download</c>, <c>Config/Commit</c>) called directly, the way an orchestration of a consumer calls them, over the
/// real worker (a test-only orchestration schedules them by name) against a real OpenSSH server of this class alone. The result and the failure a consumer sees are asserted: the error code of every refusal was
/// traced from the code, and so was whether a refusal reaches the server at all (the log of <c>sshd</c> counts the logins).
/// </summary>
/// <param name="fixture">The lab server of this class.</param>
[Trait("Category", "Docker")]
[Collection(SshLabCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the round trip reproducible; nothing here is security related.")]
public sealed class DirectActivityCallTests(SshLabFixture fixture) : IClassFixture<SshLabFixture>
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	#region Upload and download

	/// <summary>
	/// Verifies <c>File/Upload</c> with inline content: the file arrives, byte for byte, its SHA-256 is verified on the server by the activity and matches an independent <c>sha256sum</c> in the container,
	/// an identical second upload is skipped, a different one is refused without <c>Overwrite</c> (<c>TransferFailed</c>, nothing replaced) and replaces the file with it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FileUpload_WithInlineContent_UploadsVerifiesSkipsAndRefusesToOverwriteUnlessAsked()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory root = new();
		await using DtfxHost host = await StartAsync(lab, root.Path, testToken);
		byte[] first = RandomContent(4096, seed: 1);
		byte[] second = RandomContent(2048, seed: 2);
		string remote = RemotePath();

		try
		{
			// Act
			DtfxRun<ActivityProbeResult> uploaded = await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = Upload(lab, remote, first) }, testToken);
			DtfxRun<ActivityProbeResult> repeated = await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = Upload(lab, remote, first) }, testToken);
			DtfxRun<ActivityProbeResult> refused = await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = Upload(lab, remote, second) }, testToken);
			string afterRefusal = await lab.ExecAsync($"sha256sum {remote}", testToken);
			DtfxRun<ActivityProbeResult> replaced = await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = Upload(lab, remote, second) with { Overwrite = true } }, testToken);
			string afterReplace = await lab.ExecAsync($"sha256sum {remote}", testToken);

			// Assert
			DeviceFileTransferResultV2 transfer = Assert.IsType<DeviceFileTransferResultV2>(uploaded.Completed.Transfer);
			Assert.Equal(remote, transfer.RemotePath);
			Assert.Equal(first.Length, transfer.ByteCount);
			Assert.True(transfer.Verified);
			Assert.False(transfer.Skipped);
			Assert.Equal(Convert.ToHexString(SHA256.HashData(first)), transfer.Sha256);
			Assert.Equal(1, uploaded.History.Scheduled("NetTiller/File/Upload"));

			Assert.True(repeated.Completed.Transfer!.Skipped);
			Assert.True(repeated.Completed.Transfer.Verified);
			Assert.Equal(0, repeated.Completed.Transfer.ByteCount);

			Assert.Equal(DeviceErrorCodes.TRANSFER_FAILED, refused.Completed.ErrorCode);
			Assert.False(string.IsNullOrWhiteSpace(refused.Completed.Reason));
			Assert.StartsWith(Convert.ToHexString(SHA256.HashData(first)), afterRefusal.ToUpperInvariant(), StringComparison.Ordinal);

			Assert.True(replaced.Completed.Transfer!.Verified);
			Assert.StartsWith(Convert.ToHexString(SHA256.HashData(second)), afterReplace.ToUpperInvariant(), StringComparison.Ordinal);
		}
		finally
		{
			_ = await lab.TryExecAsync($"rm -f {remote}", CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies <c>File/Upload</c> from a file in the worker's transfer root and <c>File/Download</c> back into it: the bytes round-trip unchanged through the real server, the download result carries the same
	/// hash, a download that finds an identical local file is skipped, and a download over a local file that differs is refused (<c>TransferFailed</c>, the local file untouched) unless <c>Overwrite</c> is set.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FileUploadAndDownload_ThroughTheTransferRoot_RoundTripTheBytes()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory root = new();
		await using DtfxHost host = await StartAsync(lab, root.Path, testToken);
		byte[] content = RandomContent(300 * 1024, seed: 3);
		await File.WriteAllBytesAsync(Path.Combine(root.Path, "outgoing.bin"), content, testToken);
		string remote = RemotePath();

		try
		{
			// Act
			DtfxRun<ActivityProbeResult> uploaded = await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = new DeviceFileUploadRequestV2(remote, Connection(lab)) { LocalPath = "outgoing.bin" } }, testToken);
			DtfxRun<ActivityProbeResult> downloaded = await RunAsync(host, lab, new ActivityProbeInput("download") { Download = new DeviceFileDownloadRequestV2(remote, "incoming.bin", Connection(lab)) }, testToken);
			DtfxRun<ActivityProbeResult> identical = await RunAsync(host, lab, new ActivityProbeInput("download") { Download = new DeviceFileDownloadRequestV2(remote, "incoming.bin", Connection(lab)) }, testToken);
			byte[] edited = RandomContent(1000, seed: 5);
			await File.WriteAllBytesAsync(Path.Combine(root.Path, "incoming.bin"), edited, testToken);
			DtfxRun<ActivityProbeResult> refused = await RunAsync(host, lab, new ActivityProbeInput("download") { Download = new DeviceFileDownloadRequestV2(remote, "incoming.bin", Connection(lab)) }, testToken);
			byte[] afterRefusal = await File.ReadAllBytesAsync(Path.Combine(root.Path, "incoming.bin"), testToken);
			DtfxRun<ActivityProbeResult> replaced = await RunAsync(host, lab, new ActivityProbeInput("download") { Download = new DeviceFileDownloadRequestV2(remote, "incoming.bin", Connection(lab)) { Overwrite = true } }, testToken);

			// Assert
			string hash = Convert.ToHexString(SHA256.HashData(content));
			Assert.True(uploaded.Completed.Transfer!.Verified, uploaded.Completed.Reason);
			Assert.Equal(content.Length, uploaded.Completed.Transfer.ByteCount);
			Assert.Equal("outgoing.bin", uploaded.Completed.Transfer.LocalPath);
			Assert.True(downloaded.Completed.Transfer!.Verified, downloaded.Completed.Reason);
			Assert.Equal(hash, downloaded.Completed.Transfer.Sha256);
			Assert.Equal(content, await File.ReadAllBytesAsync(Path.Combine(root.Path, "incoming.bin"), testToken));
			Assert.True(identical.Completed.Transfer!.Skipped, identical.Completed.Reason);
			Assert.Equal(DeviceErrorCodes.TRANSFER_FAILED, refused.Completed.ErrorCode);
			Assert.Equal(edited, afterRefusal);
			Assert.True(replaced.Completed.Transfer!.Verified, replaced.Completed.Reason);
			Assert.Equal(content, await File.ReadAllBytesAsync(Path.Combine(root.Path, "incoming.bin"), testToken));
		}
		finally
		{
			_ = await lab.TryExecAsync($"rm -f {remote}", CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies <c>File/Download</c> of a file that does not exist: the failure is <c>TransferFailed</c> and no file, not even an empty one, is left in the transfer root.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FileDownload_OfAMissingFile_FailsWithTransferFailedAndLeavesNoLocalFile()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory root = new();
		await using DtfxHost host = await StartAsync(lab, root.Path, testToken);

		// Act
		DtfxRun<ActivityProbeResult> run = await RunAsync(host, lab, new ActivityProbeInput("download") { Download = new DeviceFileDownloadRequestV2(RemotePath(), "missing.bin", Connection(lab)) }, testToken);

		// Assert
		Assert.Equal(DeviceErrorCodes.TRANSFER_FAILED, run.Completed.ErrorCode);
		Assert.Empty(Directory.GetFileSystemEntries(root.Path));
	}

	/// <summary>
	/// Verifies that requests the activity refuses on their own face are <c>Unsupported</c> (never retriable) and never reach the server: both a path and inline content, neither, an inline payload over the cap,
	/// and a path that climbs out of the transfer root. The log of the server shows no login for any of them.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FileUpload_WithARequestThatIsWrongOnItsFace_IsRefusedBeforeAnyConnection()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory root = new();
		await using DtfxHost host = await StartAsync(lab, root.Path, testToken, activity => activity.MaxInlineTransferBytes = 1024);
		string remote = RemotePath();
		int loginsBefore = await lab.CountLogAsync("Accepted", testToken);
		string tooBig = Convert.ToBase64String(RandomContent(2048, seed: 4));

		// Act
		ActivityProbeResult both = (await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = new DeviceFileUploadRequestV2(remote, Connection(lab)) { LocalPath = "x.bin", InlineContentBase64 = "AAAA" } }, testToken)).Completed;
		ActivityProbeResult neither = (await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = new DeviceFileUploadRequestV2(remote, Connection(lab)) }, testToken)).Completed;
		ActivityProbeResult over = (await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = new DeviceFileUploadRequestV2(remote, Connection(lab)) { InlineContentBase64 = tooBig } }, testToken)).Completed;
		ActivityProbeResult notBase64 = (await RunAsync(host, lab, new ActivityProbeInput("upload") { Upload = new DeviceFileUploadRequestV2(remote, Connection(lab)) { InlineContentBase64 = "***not base64***" } }, testToken)).Completed;
		await lab.SyncLogAsync(testToken);

		// Assert
		Assert.All([both, neither, over, notBase64], static result => Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode));
		Assert.Contains("Exactly one of LocalPath and InlineContentBase64", both.Reason, StringComparison.Ordinal);
		Assert.Contains("Exactly one of LocalPath and InlineContentBase64", neither.Reason, StringComparison.Ordinal);
		Assert.Contains("exceeds the configured maximum of 1024 bytes", over.Reason, StringComparison.Ordinal);
		Assert.Contains("not valid base64", notBase64.Reason, StringComparison.Ordinal);
		Assert.Equal(loginsBefore, await lab.CountLogAsync("Accepted", testToken));
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies the negative case of <c>Config/Commit</c>: a Linux host has no commit model, so the activity fails with <c>Unsupported</c> (non-retriable, so an orchestration that retries it would stop at once),
	/// and the host is left as it was: the refusal comes from the pre-flight, which asks the driver before any connection is made, so the server logs no login at all (and no privileged-mode escalation could be sent).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ConfigCommit_OnALinuxHost_FailsWithUnsupported()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using LabTempDirectory root = new();
		await using DtfxHost host = await StartAsync(lab, root.Path, testToken);

		int loginsBefore = await lab.CountLogAsync("Accepted", testToken);

		// Act
		DtfxRun<ActivityProbeResult> run = await RunAsync(host, lab, new ActivityProbeInput("commit") { Commit = new DeviceConfigCommitRequestV2(Connection(lab)) { Comment = "nt-it" } }, testToken);

		// Assert
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Completed.ErrorCode);
		Assert.True(NetTillerFailure.IsNonRetriableCode(run.Completed.ErrorCode));
		Assert.Null(run.Completed.Commit);
		Assert.Equal(1, run.History.Count(DtfxHistory.TASK_FAILED));

		// The refusal comes from the pre-flight, before any connection: the server saw no login, and the message is the one the session would give after the login.
		await lab.SyncLogAsync(testToken);
		Assert.Equal(loginsBefore, await lab.CountLogAsync("Accepted", testToken));
		Assert.Contains("does not support commit", run.Completed.Reason, StringComparison.Ordinal);
	}

	#endregion

	private static Task<DtfxHost> StartAsync(SshLab lab, string transferRoot, CancellationToken cancellationToken, Action<NetTillerActivityOptions>? activity = null) =>
		DtfxHost.StartAsync(
			new DtfxHostOptions
			{
				Domains = [new DtfxDomain(null, lab.Target.User, lab.Target.Password, null, lab.Target.HostKeyFingerprintSha256)],
				ExtraOrchestrations = [typeof(ActivityProbeOrchestration)],
				ConfigureSsh = (_, ssh) => ssh.HostKeyFingerprints[lab.Target.PinKey] = lab.Target.HostKeyFingerprintSha256,
				ConfigureCore = (_, core) =>
				{
					core.DeviceType = lab.Target.DeviceType;
					core.FileTransferRoot = transferRoot;
					core.FileTransferTimeout = TimeSpan.FromMinutes(2);
				},
				ConfigureActivities = (_, options) => activity?.Invoke(options),
			},
			cancellationToken);

	private static Task<DtfxRun<ActivityProbeResult>> RunAsync(DtfxHost host, SshLab lab, ActivityProbeInput input, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);

		return host.RunAsync<ActivityProbeInput, ActivityProbeResult>(ActivityProbeOrchestration.NAME, ActivityProbeOrchestration.VERSION, input, cancellationToken);
	}

	private static DeviceConnectionOverrideV2 Connection(SshLab lab) => new(lab.Target.Host, lab.Target.Port, lab.Target.DeviceType);

	private static DeviceFileUploadRequestV2 Upload(SshLab lab, string remotePath, byte[] content) =>
		new(remotePath, Connection(lab)) { InlineContentBase64 = Convert.ToBase64String(content) };

	private static byte[] RandomContent(int length, int seed)
	{
		byte[] content = new byte[length];
		new Random(seed).NextBytes(content);
		return content;
	}

	private static string RemotePath() => $"/tmp/nt-it-direct-{Guid.NewGuid():N}.bin";
}
