// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Proves <see cref="SftpActivities"/> confines <c>LocalPath</c> to <see cref="SshOptions.AllowedLocalRoots"/>
/// before ever attempting a connection, for both upload and download.
/// </summary>
/// <remarks>
/// No test configures a reachable <see cref="SshOptions.Host"/>: a refusal that happened after connecting (or not at
/// all) would surface as a host-configuration failure instead of the LocalPath failure these tests assert.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SftpActivitiesLocalPathTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("sftp-activities-root-").FullName;

	[Fact]
	public async Task UploadV1Async_NoAllowedRoots_FailsBeforeConnecting()
	{
		SftpActivities activities = new(new SshOptions(), logger: null, meterFactory: null);
		SftpUploadRequestV1 request = new("remote/path.txt", LocalPath: "/etc/passwd");

		DurableTaskFailureException exception = await Assert
			.ThrowsAsync<DurableTaskFailureException>(() => activities.UploadV1Async(request))
			.ConfigureAwait(true);

		Assert.Contains("AllowedLocalRoots", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task DownloadV1Async_NoAllowedRoots_FailsBeforeConnecting()
	{
		SftpActivities activities = new(new SshOptions(), logger: null, meterFactory: null);
		SftpDownloadRequestV1 request = new("remote/path.txt", LocalPath: "/tmp/anywhere.txt");

		DurableTaskFailureException exception = await Assert
			.ThrowsAsync<DurableTaskFailureException>(() => activities.DownloadV1Async(request))
			.ConfigureAwait(true);

		Assert.Contains("AllowedLocalRoots", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task UploadV1Async_PathOutsideRoot_IsRefused()
	{
		SftpActivities activities = new(CreateOptions(), logger: null, meterFactory: null);
		SftpUploadRequestV1 request = new("remote/path.txt", LocalPath: "/etc/passwd");

		DurableTaskFailureException exception = await Assert
			.ThrowsAsync<DurableTaskFailureException>(() => activities.UploadV1Async(request))
			.ConfigureAwait(true);

		Assert.Contains("is not allowed", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task DownloadV1Async_PathOutsideRoot_IsRefused()
	{
		SftpActivities activities = new(CreateOptions(), logger: null, meterFactory: null);
		SftpDownloadRequestV1 request = new("remote/path.txt", LocalPath: Path.Combine(Path.GetTempPath(), "outside-root.txt"));

		DurableTaskFailureException exception = await Assert
			.ThrowsAsync<DurableTaskFailureException>(() => activities.DownloadV1Async(request))
			.ConfigureAwait(true);

		Assert.Contains("is not allowed", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task UploadV1Async_TraversalOutOfRoot_IsRefused()
	{
		SftpActivities activities = new(CreateOptions(), logger: null, meterFactory: null);
		SftpUploadRequestV1 request = new("remote/path.txt", LocalPath: Path.Combine(_root, "..", "..", "etc", "passwd"));

		DurableTaskFailureException exception = await Assert
			.ThrowsAsync<DurableTaskFailureException>(() => activities.UploadV1Async(request))
			.ConfigureAwait(true);

		Assert.Contains("is not allowed", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task DownloadV1Async_TraversalOutOfRoot_IsRefused()
	{
		SftpActivities activities = new(CreateOptions(), logger: null, meterFactory: null);
		SftpDownloadRequestV1 request = new("remote/path.txt", LocalPath: Path.Combine(_root, "..", "escaped.txt"));

		DurableTaskFailureException exception = await Assert
			.ThrowsAsync<DurableTaskFailureException>(() => activities.DownloadV1Async(request))
			.ConfigureAwait(true);

		Assert.Contains("is not allowed", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task UploadV1Async_PathInsideRoot_PassesThePolicy()
	{
		SftpActivities activities = new(CreateOptions(), logger: null, meterFactory: null);
		SftpUploadRequestV1 request = new("remote/path.txt", LocalPath: Path.Combine(_root, "file.txt"));

		// The policy lets the request through, so it fails later, on the missing host.
		DurableTaskFailureException exception = await Assert
			.ThrowsAsync<DurableTaskFailureException>(() => activities.UploadV1Async(request))
			.ConfigureAwait(true);

		Assert.DoesNotContain("is not allowed", exception.Message, StringComparison.Ordinal);
		Assert.Contains("SSH host is not configured", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task DownloadV1Async_PathInsideRoot_PassesThePolicy()
	{
		SftpActivities activities = new(CreateOptions(), logger: null, meterFactory: null);
		SftpDownloadRequestV1 request = new("remote/path.txt", LocalPath: Path.Combine(_root, "file.txt"));

		DurableTaskFailureException exception = await Assert
			.ThrowsAsync<DurableTaskFailureException>(() => activities.DownloadV1Async(request))
			.ConfigureAwait(true);

		Assert.DoesNotContain("is not allowed", exception.Message, StringComparison.Ordinal);
		Assert.Contains("SSH host is not configured", exception.Message, StringComparison.Ordinal);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Directory.Delete(_root, recursive: true);
		GC.SuppressFinalize(this);
	}

	private SshOptions CreateOptions()
	{
		SshOptions options = new();
		options.AllowedLocalRoots.Add(_root);
		return options;
	}
}
