// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Packets;

// The debug listener runs where the transport reads (RFC 4253 section 11.3).
public sealed partial class PacketProtocolTests
{
	[Fact]
	[Trait("Case", "TC-TRANSPORT-058")]
	[SuppressMessage("Usage", "xUnit1031:Do not use blocking task operations in test method", Justification = "A listener is not asynchronous, and blocking in it is what is tested.")]
	public async Task DisposingFromTheDebugListener_DoesNotWaitForItself()
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		SshTransport? transport = null;
		TaskCompletionSource<bool> disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		options.DebugListener = _ => disposed.TrySetResult(transport!.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5)));
		transport = await session.ConnectServerAsync(options);
		byte[] debug = new PeerDataWriter().WriteByte(SshMessageNumbers.DEBUG).WriteByte(1).WriteString("text").WriteString("").ToArray();

		await session.SendAsync(debug);

		Assert.True(await disposed.Task.WaitAsync(session.Token));
		await transport.Closed.WaitAsync(session.Token);
	}
}
