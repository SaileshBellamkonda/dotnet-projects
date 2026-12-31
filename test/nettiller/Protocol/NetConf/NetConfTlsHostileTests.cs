// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A server that completes, or does not complete, the TLS handshake and then misbehaves: each ends within a bound with the exception of the library and without a secret.</summary>
public sealed class NetConfTlsHostileTests : IDisposable
{
	private readonly NetConfTestCertificates _certificates = new();

	private readonly ListLoggerProvider _log = new();

	private readonly CancellationTokenSource _limit = new(TimeSpan.FromSeconds(60));

	public void Dispose()
	{
		_certificates.Dispose();
		_log.Dispose();
		_limit.Dispose();
	}

	[Theory]
	[InlineData(NetConfTlsBehaviour.PlainText, typeof(DeviceConnectionException))]
	[InlineData(NetConfTlsBehaviour.StallHandshake, typeof(DeviceConnectTimeoutException))]
	[InlineData(NetConfTlsBehaviour.CloseAfterHandshake, typeof(DeviceConnectionException))]
	[InlineData(NetConfTlsBehaviour.GarbageAfterHandshake, typeof(DeviceProtocolException))]
	[InlineData(NetConfTlsBehaviour.HelloFlood, typeof(DeviceProtocolException))]
	internal async Task AHostileServer_EndsWithTheDocumentedException(NetConfTlsBehaviour behaviour, Type expected)
	{
		X509Certificate2 server = _certificates.SelfSigned();
		X509Certificate2 client = _certificates.Client();
		DeviceCredentials credentials = new("netops") { ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = NetConfTestCertificates.KeyPem(client) };
		await using NetConfTlsLoopbackFixture fixture = new(server) { Behaviour = behaviour };
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol(options =>
		{
			options.MaxMessageBytes = 256 * 1024;
			options.Tls.TrustMode = NetConfTrustMode.PinnedOnly;
			options.Tls.ServerCertificatePins.Add(NetConfTestCertificates.Pin(server));
			options.Tls.HandshakeTimeout = TimeSpan.FromSeconds(1);
		});
		_ = services.AddLogging(_log);
		await using ServiceProvider provider = services.BuildServiceProvider();

		Exception? failure = await Record.ExceptionAsync(
			() => provider.GetRequiredService<INetConfClient>().GetAsync(new("127.0.0.1", fixture.Port, "generic") { Credentials = credentials }, cancellationToken: _limit.Token));

		// The TLS of Windows may wait for the rest of a record that plain text seems to start, until the handshake times out.
		if (OperatingSystem.IsWindows() && behaviour == NetConfTlsBehaviour.PlainText && failure is DeviceConnectTimeoutException)
		{
			expected = typeof(DeviceConnectTimeoutException);
		}

		Assert.IsType(expected, failure);
		Assert.False(_limit.IsCancellationRequested);
		string everything = failure + string.Join('\n', _log.Entries.Select(static entry => entry.Message));
		Assert.DoesNotContain(credentials.ClientCertificateKeyPem!.Split('\n')[1].Trim(), everything, StringComparison.Ordinal);
		Assert.DoesNotContain(credentials.ClientCertificatePem!.Split('\n')[1].Trim(), everything, StringComparison.Ordinal);
	}

	// A server that closes on a refused client can make the write fail first; the read holds the reason, so its failure is the one that is reported.
	[Fact]
	public async Task AWriteThatFailsBeforeTheRead_ReportsWhatTheReadFound()
	{
		using BrokenWriteStream stream = new();

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => NetConfSession.OpenAsync(stream, new(), TimeProvider.System, _limit.Token));

		Assert.Equal("The NETCONF server refused the client certificate.", failure.Message);
		Assert.True(failure.IsDeviceRefusal);
	}

	private sealed class BrokenWriteStream : Stream
	{
		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			await Task.Delay(100, cancellationToken).ConfigureAwait(false);
			throw NetConfTlsAlert.Refusal();
		}

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromException(new IOException("Broken pipe."));

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
