// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>What of the telemetry is said by a network process is marked so, and bounded.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(TelemetryGroup.NAME)]
public sealed class NetworkTelemetryTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public NetworkTelemetryTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SEPARATION-108")]
	public async Task WhatTheNetworkProcessMeasured_IsMarkedAsReported()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);

		Assert.Equal("ok", await client.RunAsync("ok", Token));
		await Waiting.UntilAsync(() => telemetry.Stopped.Count(static span => span.OperationName is "ssh.channel.open" or "ssh.session.start") == 2, Token);

		object? reported = ServerAuthorities.UnderTest == ServerAuthorityKind.Remote ? true : null;
		Assert.All(
			telemetry.Stopped.Where(static span => span.OperationName is "ssh.channel.open" or "ssh.session.start"),
			span => Assert.Equal(reported, span.GetTagItem("ssh.reported")));
		Assert.All(
			telemetry.Stopped.Where(static span => span.OperationName is "ssh.accept" or "ssh.authenticate"),
			static span => Assert.Null(span.GetTagItem("ssh.reported")));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-109")]
	public void ReportedMeasurement_TakesOnlyWhatTheListsHold()
	{
		SshMonitorSpan? unknown = SshMonitorSpan.Of(session: false, "made-up@example.com", errorType: null, reason: 0, TimeSpan.Zero);
		SshMonitorSpan bounded = SshMonitorSpan.Of(session: true, "exec", "Made.Up.Exception", reason: 0, TimeSpan.FromDays(400))!;

		Assert.Null(unknown);
		Assert.Equal("other", bounded.ErrorName);
		Assert.Equal(TimeSpan.FromDays(1), bounded.Duration);

		foreach (SshMonitorSpan beyond in (SshMonitorSpan[])
		[
			new() { Value = 200 },
			new() { Session = true, Error = 200 },
		])
		{
			Assert.Throws<SshException>(() => SshMonitorCodec.Write(beyond, new ArrayBufferWriter<byte>()));
		}
	}
}
