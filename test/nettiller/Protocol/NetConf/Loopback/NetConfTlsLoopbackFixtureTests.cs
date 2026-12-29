// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>A plain TLS client, no class of the package, reaches the server of the fixture (RFC 7589 sections 2 and 3, RFC 6242 section 4.1).</summary>
public sealed class NetConfTlsLoopbackFixtureTests : IDisposable
{
	private readonly NetConfTestCertificates _certificates = new();

	public void Dispose() => _certificates.Dispose();

	[Fact]
	public async Task APlainTlsClient_PresentsItsCertificateAndExchangesHellos()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromSeconds(30));
		X509Certificate2 client = _certificates.Client();
		await using NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned());
		using TcpClient tcp = new();
		await tcp.ConnectAsync(IPAddress.Loopback, fixture.Port, limit.Token);
		await using SslStream secured = new(tcp.GetStream());

#pragma warning disable CA5359 // the client of this test checks nothing; trust is tested elsewhere
		await secured.AuthenticateAsClientAsync(
			new SslClientAuthenticationOptions { TargetHost = "localhost", ClientCertificates = [client], RemoteCertificateValidationCallback = static (_, _, _, _) => true },
			limit.Token);
#pragma warning restore CA5359
		await secured.WriteAsync("<hello xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><capabilities><capability>urn:ietf:params:netconf:base:1.0</capability></capabilities></hello>]]>]]>"u8.ToArray(), limit.Token);
		StringBuilder reply = new();
		byte[] buffer = new byte[4096];
		while (!reply.ToString().Contains("]]>]]>", StringComparison.Ordinal))
		{
			int read = await secured.ReadAsync(buffer, limit.Token);
			Assert.True(read > 0);
			_ = reply.Append(Encoding.UTF8.GetString(buffer, 0, read));
		}

		Assert.Contains("session-id", reply.ToString(), StringComparison.Ordinal);
		Assert.Equal(client.Thumbprint, Assert.Single(fixture.Connections).ClientCertificate);
	}

	[Fact]
	public async Task AStalledHandshake_DoesNotHoldTheFixtureOpen()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromSeconds(30));
		NetConfTlsLoopbackFixture fixture = new(_certificates.SelfSigned()) { Behaviour = NetConfTlsBehaviour.StallHandshake };
		using TcpClient tcp = new();
		await tcp.ConnectAsync(IPAddress.Loopback, fixture.Port, limit.Token);

		await fixture.DisposeAsync().AsTask().WaitAsync(limit.Token);
	}
}
