// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>What a transfer of the SFTP client reports of itself, and what it never reports.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelemetryTests : IDisposable
{
	private const int CHUNK = 32768;
	private const int LENGTH = 100_000;
	private const int PARTIAL = 40_000;
	private const string PATH = "/canary-folder/canary-file-6120";
	private const string SPAN = "ssh.sftp.transfer";
	private const string DURATION = "ssh.sftp.client.transfer.duration";
	private const string BYTES = "ssh.sftp.client.transfer.io";
	private const string UPLOAD = "ssh.sftp.transfer.direction=upload";
	private const string DOWNLOAD = "ssh.sftp.transfer.direction=download";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly byte[] _content = [.. Enumerable.Range(0, LENGTH).Select(static index => (byte)(index % 251))];

	public TelemetryTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SFTP3-051")]
	public async Task UploadAndDownload_AreTracedAndMeasured_WithoutThePath()
	{
		using TelemetryRecorder telemetry = new();
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(_content);
		using MemoryStream target = new();

		await client.UploadAsync(source, PATH, cancellationToken: Token);
		await client.DownloadAsync(PATH, target, cancellationToken: Token);

		Assert.Equal(["upload", "download"], telemetry.Stopped.Select(static span => span.GetTagItem("ssh.sftp.transfer.direction")));
		Assert.All(telemetry.Stopped, static span =>
		{
			Assert.Equal(SPAN, span.OperationName);
			Assert.Equal(ActivityKind.Client, span.Kind);
			Assert.Equal((long)LENGTH, span.GetTagItem("ssh.sftp.transfer.bytes"));
			Assert.Equal(ActivityStatusCode.Unset, span.Status);
		});
		Assert.Equal([UPLOAD, DOWNLOAD], telemetry.Of(DURATION).Select(static measured => measured.Tags));
		Assert.Equal(LENGTH, telemetry.Of(BYTES).Where(static measured => measured.Tags == UPLOAD).Sum(static measured => measured.Value));
		Assert.Equal(LENGTH, telemetry.Of(BYTES).Where(static measured => measured.Tags == DOWNLOAD).Sum(static measured => measured.Value));
		Assert.DoesNotContain(telemetry.Everything, static text => text.Contains("canary", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-051")]
	public async Task FailedTransfer_IsNamedByTheTypeOfItsError()
	{
		using TelemetryRecorder telemetry = new();
		await using FakeSftpServer server = new();
		server.Files[PATH] = new MemoryStream(_content);
		server.Override = static request =>
		{
			if (request.Type != READ)
			{
				return null;
			}

			PeerDataReader body = request.Read();
			_ = body.ReadString();

			return body.ReadUInt64() == 2 * CHUNK ? [Status(request.Id, FAILURE)] : null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();

		await Assert.ThrowsAsync<SshSftpTransferException>(async () => await client.DownloadAsync(PATH, target, cancellationToken: Token));

		string error = $"error.type={typeof(SshSftpTransferException).FullName}";
		Activity span = Assert.Single(telemetry.Stopped);
		Assert.Equal(typeof(SshSftpTransferException).FullName, span.GetTagItem("error.type"));
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Equal(2L * CHUNK, span.GetTagItem("ssh.sftp.transfer.bytes"));
		Assert.Equal($"{error};{DOWNLOAD}", Assert.Single(telemetry.Of(DURATION)).Tags);
		Assert.Equal(2 * CHUNK, telemetry.Of(BYTES).Sum(static measured => measured.Value));
		Assert.DoesNotContain(telemetry.Everything, static text => text.Contains("canary", StringComparison.Ordinal));
	}

	// What a file holds is channel data, which no span, metric or error of the client may carry.
	[Fact]
	[Trait("Case", "TC-CLIENT-036")]
	public async Task FileContent_IsInNoSpanMetricOrError()
	{
		using TelemetryRecorder telemetry = new();
		await using FakeSftpServer server = new();
		server.Override = static request => request.Type == WRITE ? [Status(request.Id, FAILURE)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		byte[] content = [.. Enumerable.Repeat("canary-content;"u8.ToArray(), 4000).SelectMany(static part => part)];
		using MemoryStream source = new(content);
		using MemoryStream target = new();

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(async () => await client.UploadAsync(source, PATH, cancellationToken: Token));
		server.Override = null;
		source.Position = 0;
		await client.UploadAsync(source, PATH, cancellationToken: Token);
		await client.DownloadAsync(PATH, target, cancellationToken: Token);

		Assert.Equal(content, target.ToArray());
		Assert.NotEmpty(telemetry.Stopped);
		Assert.DoesNotContain([.. telemetry.Everything, failure.ToString()], static text => text.Contains("canary-content", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-051")]
	public async Task ResumedDownload_CountsOnlyWhatMoved()
	{
		using TelemetryRecorder telemetry = new();
		await using FakeSftpServer server = new();
		server.Files[PATH] = new MemoryStream(_content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();
		await target.WriteAsync(_content.AsMemory(0, PARTIAL), Token);

		await client.DownloadAsync(PATH, target, new SshSftpTransferOptions { Resume = true }, cancellationToken: Token);

		Assert.Equal((long)(LENGTH - PARTIAL), Assert.Single(telemetry.Stopped).GetTagItem("ssh.sftp.transfer.bytes"));
		Assert.Equal(LENGTH - PARTIAL, telemetry.Of(BYTES).Sum(static measured => measured.Value));
	}
}
