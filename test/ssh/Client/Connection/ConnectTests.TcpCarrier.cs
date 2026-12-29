// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>The carrier a client uses when none is registered (RFC 4253 section 4).</summary>
public sealed partial class ConnectTests
{
	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("localhost")]
	[Trait("Case", "TC-CONNECT-001")]
	public async Task WithoutARegisteredConnector_TcpCarriesTheBytes(string host)
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		await using ServiceProvider provider = Unregistered();

		Task<ISshConnection> connecting = provider.GetRequiredService<ISshClient>()
			.ConnectAsync(At(host, ((IPEndPoint)listener.LocalEndpoint).Port), Token)
			.AsTask();

		using (TcpClient accepted = await listener.AcceptTcpClientAsync(Token))
		{
			using StreamReader reader = new(accepted.GetStream(), Encoding.ASCII);
			Assert.StartsWith("SSH-2.0-", await reader.ReadLineAsync(Token), StringComparison.Ordinal);
		}

		// The server closed without a word, which ends the handshake.
		await Assert.ThrowsAsync<SshDisconnectedException>(() => connecting);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-004")]
	public async Task NothingListeningOnThePort_IsATcpFailure()
	{
		int port;

		using (TcpListener listener = new(IPAddress.Loopback, 0))
		{
			listener.Start();
			port = ((IPEndPoint)listener.LocalEndpoint).Port;
		}

		await using ServiceProvider provider = Unregistered();

		SshCarrierException failure = await Assert.ThrowsAsync<SshCarrierException>(
			() => provider.GetRequiredService<ISshClient>().ConnectAsync(At("127.0.0.1", port), Token).AsTask());

		Assert.Equal("tcp", failure.Layer);
		Assert.IsType<SocketException>(failure.InnerException);
	}

	private static ServiceProvider Unregistered()
	{
		ServiceCollection services = new();
		services.AddSshClient();

		return services.BuildServiceProvider();
	}

	private static SshConnectionIdentity At(string host, int port) => new()
	{
		HostName = host,
		Port = port,
		UserName = TestServer.USER,
	};
}
