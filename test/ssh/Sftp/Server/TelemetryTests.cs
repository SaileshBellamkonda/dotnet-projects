// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>What a session of the SFTP server reports of itself, and what it never reports.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(TelemetryGroup.NAME)]
public sealed class TelemetryTests : IDisposable
{
	private const string SPAN = "ssh.sftp.transfer";
	private const string SESSIONS = "ssh.sftp.server.sessions";
	private const string REQUESTS = "ssh.sftp.server.requests";
	private const string DURATION = "ssh.sftp.server.transfer.duration";
	private const string BYTES = "ssh.sftp.server.transfer.io";
	private const string DIRECTION = "ssh.sftp.transfer.direction";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TelemetryTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SFTPSRV-042")]
	public async Task Session_ReportsItsRequestsAndTransfers()
	{
		using TelemetryRecorder telemetry = new();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = new MemoryFiles() });
		SftpClient client = await host.OpenAsync(Token);
		byte[] content = [.. Enumerable.Repeat((byte)'x', 100)];

		Assert.Equal(OK, await client.UploadAsync("a", content, Token));
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		Assert.Equal(DATA, (await client.ReadAsync(handle, 0, 1000, Token)).Type);
		Assert.Equal(EOF, (await client.ReadAsync(handle, 100, 1000, Token)).Status);
		Assert.Equal(OK, (await client.HandleAsync(CLOSE, handle, Token)).Status);
		Assert.Equal(NO_SUCH_FILE, (await client.PathAsync(STAT, "missing", Token)).Status);
		await client.DisposeAsync();
		await UntilAsync(() => telemetry.Of(SESSIONS).Length == 2);

		Assert.Equal([1, -1], telemetry.Of(SESSIONS).Select(static measured => measured.Value));
		Assert.Equal(
			["open/Ok", "write/Ok", "close/Ok", "open/Ok", "read/Ok", "read/Eof", "close/Ok", "stat/NoSuchFile"],
			telemetry.Of(REQUESTS).Select(static measured => measured.Tags.Replace("ssh.sftp.request=", string.Empty, StringComparison.Ordinal).Replace(";ssh.sftp.status=", "/", StringComparison.Ordinal)));
		Assert.Equal(
			[(100, $"{DIRECTION}=upload"), (100, $"{DIRECTION}=download")],
			telemetry.Of(BYTES));
		Assert.Equal([$"{DIRECTION}=upload", $"{DIRECTION}=download"], telemetry.Of(DURATION).Select(static measured => measured.Tags));
		Assert.Equal(["upload", "download"], telemetry.Stopped.Select(static span => span.GetTagItem(DIRECTION)));
		Assert.All(telemetry.Stopped, static span =>
		{
			Assert.Equal(SPAN, span.OperationName);
			Assert.Equal(ActivityKind.Server, span.Kind);
			Assert.Equal(100L, span.GetTagItem("ssh.sftp.transfer.bytes"));
			Assert.Equal(ActivityStatusCode.Unset, span.Status);
		});
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-042")]
	public async Task HandleLeftOpen_EndsItsTransferAsAbandoned()
	{
		using TelemetryRecorder telemetry = new();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = new MemoryFiles() });
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = await client.CreateAsync("a", Token);
		Assert.Equal(OK, await client.WriteAsync(handle, 0, "half"u8.ToArray(), Token));

		await client.DisposeAsync();
		await UntilAsync(() => !telemetry.Stopped.IsEmpty);

		Activity span = Assert.Single(telemetry.Stopped);
		Assert.Equal("abandoned", span.GetTagItem("error.type"));
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Equal($"error.type=abandoned;{DIRECTION}=upload", Assert.Single(telemetry.Of(DURATION)).Tags);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-042")]
	public async Task RefusedRead_FailsTheTransferOfItsHandle()
	{
		using TelemetryRecorder telemetry = new();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = new MemoryFiles() });
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_WRITE | FXF_CREAT, Token)).Handle;

		Assert.Equal(PERMISSION_DENIED, (await client.ReadAsync(handle, 0, 10, Token)).Status);
		Assert.Equal(OK, (await client.HandleAsync(CLOSE, handle, Token)).Status);

		Activity span = Assert.Single(telemetry.Stopped);
		Assert.Equal("download", span.GetTagItem(DIRECTION));
		Assert.Equal(0L, span.GetTagItem("ssh.sftp.transfer.bytes"));
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.NotNull(span.GetTagItem("error.type"));
		Assert.Empty(telemetry.Of(BYTES));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-043")]
	public async Task WhatTheClientMadeUp_IsNeverAName()
	{
		using TelemetryRecorder telemetry = new();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = new MemoryFiles() });
		SftpClient client = await host.OpenAsync(Token);

		_ = await client.ExtendedAsync("canary-extension@contoso.example", Token);
		_ = await client.RequestAsync(199, Token);
		_ = await client.PathAsync(STAT, "/canary-folder/canary-file", Token);
		byte[] handle = await client.CreateAsync("canary-upload", Token);
		_ = await client.WriteAsync(handle, 0, "canary-content"u8.ToArray(), Token);
		_ = await client.HandleAsync(CLOSE, handle, Token);

		string[] requests = [.. telemetry.Of(REQUESTS).Select(static measured => measured.Tags)];
		Assert.Equal("ssh.sftp.request=extended;ssh.sftp.status=OperationUnsupported", requests[0]);
		Assert.StartsWith("ssh.sftp.request=other;", requests[1], StringComparison.Ordinal);
		Assert.DoesNotContain(telemetry.Everything, static text => text.Contains("canary", StringComparison.Ordinal) || text.Contains("199", StringComparison.Ordinal));
	}

	private async Task UntilAsync(Func<bool> condition)
	{
		while (!condition())
		{
			await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
		}
	}
}
