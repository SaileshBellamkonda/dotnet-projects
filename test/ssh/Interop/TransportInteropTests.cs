// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Interop.OpenSsh;
using GoldBull.Ssh.Interop.Peers;

namespace GoldBull.Ssh.Interop;

/// <summary>
/// The transport against OpenSSH in both directions: every key exchange method, host key algorithm, cipher, MAC and
/// compression the two have in common, strict key exchange, and new keys in the middle of a session.
/// </summary>
/// <remarks>
/// <para>
/// A case puts one name ahead on our end (our client), or leaves the other end only that name (their client), and reads
/// back what was negotiated, so that no case passes with another algorithm than the one it is about. Data then crosses
/// both ways, which a wrong key, sequence number or length breaks.
/// </para>
/// <para>
/// The post-quantum hybrids of the libraries (<c>mlkem768nistp256-sha256</c>, <c>mlkem1024nistp384-sha384</c>) and the
/// AEAD names of RFC 5647 are not here: the peer has none of them.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6, 7 and 9; RFC 5656; RFC 8268; RFC 8332; RFC 8709; RFC 8731;
/// draft-ietf-sshm-strict-kex-03; draft-miller-sshm-aes-gcm-01; draft-ietf-sshm-chacha20-poly1305-04;
/// draft-miller-secsh-compression-delayed-00.
/// </para>
/// </remarks>
[Collection(nameof(OpenSshServerCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportInteropTests : IDisposable
{
	private const int LENGTH = 256 * 1024;

	private readonly OpenSshServerFixture _server;
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TransportInteropTests(OpenSshServerFixture server)
	{
		ArgumentNullException.ThrowIfNull(server);
		_server = server;
		_ = server.RequireContainer();
		_timeout.CancelAfter(TimeSpan.FromMinutes(2));
	}

	private CancellationToken Token => _timeout.Token;

	// Our client, their server: the key exchange methods (RFC 5656 section 4, RFC 8731, RFC 8268).
	[Theory]
	[InlineData("ecdh-sha2-nistp256")]
	[InlineData("ecdh-sha2-nistp384")]
	[InlineData("ecdh-sha2-nistp521")]
	[InlineData("curve25519-sha256")]
	[InlineData("diffie-hellman-group14-sha256")]
	[InlineData("curve25519-sha256@libssh.org")]
	[InlineData("diffie-hellman-group16-sha512")]
	[InlineData("diffie-hellman-group18-sha512")]
	[InlineData("diffie-hellman-group-exchange-sha256")]
	[InlineData("diffie-hellman-group14-sha1")]
	[InlineData("diffie-hellman-group-exchange-sha1")]
	[InlineData("diffie-hellman-group1-sha1")]
	public async Task OurClient_KeyExchange(string name)
	{
		SshNegotiatedAlgorithms used = await ConnectAndEchoAsync(SshAlgorithmCategory.KeyExchange, name);

		Assert.Equal(name, used.KeyExchange);
	}

	// Our client verifies the signature of their server over the exchange hash (RFC 4253 section 8).
	[Theory]
	[InlineData("ecdsa-sha2-nistp256")]
	[InlineData("ecdsa-sha2-nistp384")]
	[InlineData("ecdsa-sha2-nistp521")]
	[InlineData("rsa-sha2-256")]
	[InlineData("rsa-sha2-512")]
	[InlineData("ssh-ed25519")]
	[InlineData("ssh-rsa")]
	public async Task OurClient_HostKey(string name)
	{
		SshNegotiatedAlgorithms used = await ConnectAndEchoAsync(SshAlgorithmCategory.HostKey, name);

		Assert.Equal(name, used.HostKey);
	}

	// Our client and their server protect packets both ways with one cipher.
	[Theory]
	[InlineData("aes256-gcm@openssh.com")]
	[InlineData("aes128-gcm@openssh.com")]
	[InlineData("aes256-ctr")]
	[InlineData("aes192-ctr")]
	[InlineData("aes128-ctr")]
	[InlineData("aes256-cbc")]
	[InlineData("aes192-cbc")]
	[InlineData("aes128-cbc")]
	[InlineData("3des-cbc")]
	public async Task OurClient_Cipher(string name)
	{
		SshNegotiatedAlgorithms used = await ConnectAndEchoAsync(SshAlgorithmCategory.Cipher, name);

		Assert.Equal(name, used.CipherClientToServer);
		Assert.Equal(name, used.CipherServerToClient);
	}

	// The cipher of the consumer sample, which carries the authentication tag and encrypts the length apart
	// (draft-ietf-sshm-chacha20-poly1305-04). Under this cipher a packet of the smallest size its alignment allows is
	// shorter than the 16 bytes that RFC 4253 section 6 asks for, and our receiver takes it.
	[Fact]
	public async Task OurClient_ChaCha20Poly1305()
	{
		SshNegotiatedAlgorithms used = await ConnectAndEchoAsync(SshAlgorithmCategory.Cipher, "chacha20-poly1305@openssh.com");

		Assert.Equal("chacha20-poly1305@openssh.com", used.CipherClientToServer);
		Assert.Equal("chacha20-poly1305@openssh.com", used.CipherServerToClient);
	}

	// Each MAC, beside a cipher that does not authenticate by itself (RFC 4253 section 6.4).
	[Theory]
	[InlineData("hmac-sha2-512")]
	[InlineData("hmac-sha2-256")]
	[InlineData("hmac-sha1")]
	[InlineData("hmac-sha1-96")]
	[InlineData("hmac-md5")]
	[InlineData("hmac-md5-96")]
	public async Task OurClient_Mac(string name)
	{
		SshNegotiatedAlgorithms used = await ConnectAndEchoAsync(
			SshAlgorithmCategory.Mac,
			name,
			algorithms => InteropAlgorithms.Prefer(algorithms, SshAlgorithmCategory.Cipher, "aes128-ctr"));

		Assert.Equal(name, used.MacClientToServer);
		Assert.Equal(name, used.MacServerToClient);
	}

	// Compression that starts after the user is in (draft-miller-secsh-compression-delayed-00 section 3).
	[Fact]
	public async Task OurClient_DelayedCompression()
	{
		SshNegotiatedAlgorithms used = await ConnectAndEchoAsync(SshAlgorithmCategory.Compression, "zlib@openssh.com");

		Assert.Equal("zlib@openssh.com", used.CompressionClientToServer);
		Assert.Equal("zlib@openssh.com", used.CompressionServerToClient);
	}

	// The three algorithms of the sample at once: a consumer's key exchange, host key and cipher reach a real server.
	[Fact]
	public async Task OurClient_AlgorithmsOfAConsumer()
	{
		await using OurClient client = new(_server, builder => builder.ConfigureAlgorithms(algorithms =>
		{
			InteropAlgorithms.Prefer(algorithms, SshAlgorithmCategory.KeyExchange, "curve25519-sha256");
			InteropAlgorithms.Prefer(algorithms, SshAlgorithmCategory.HostKey, "ssh-ed25519");
			InteropAlgorithms.Prefer(algorithms, SshAlgorithmCategory.Cipher, "chacha20-poly1305@openssh.com");
		}));
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);

		await OurClient.AssertEchoesAsync(connection, LENGTH, Token);

		Assert.Equal(
			("curve25519-sha256", "ssh-ed25519", "chacha20-poly1305@openssh.com"),
			(connection.Algorithms.KeyExchange, connection.Algorithms.HostKey, connection.Algorithms.CipherClientToServer));
	}

	// Their server offers strict key exchange, so both ends number packets from zero after every NEWKEYS. A MAC covers the
	// number, so data that arrives before and after new keys shows that both ends counted alike.
	[Fact]
	public async Task OurClient_StrictKeyExchange()
	{
		await using OurClient client = new(_server, builder => builder.ConfigureAlgorithms(static algorithms =>
			InteropAlgorithms.Prefer(algorithms, SshAlgorithmCategory.Cipher, "aes256-ctr")));
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		await OurClient.AssertEchoesAsync(connection, LENGTH, Token);

		await connection.RequestKeyExchangeAsync(Token);
		await OurClient.AssertEchoesAsync(connection, LENGTH, Token);

		// The first key exchange message of each side is in the clear.
		TappedCarrier carrier = Assert.Single(client.Carriers);
		Assert.Contains("kex-strict-s-v00@openssh.com", Encoding.Latin1.GetString(carrier.CopySeen()), StringComparison.Ordinal);
		Assert.Equal("aes256-ctr", connection.Algorithms.CipherClientToServer);
	}

	// New keys that our client asks for. The session identifier stays that of the first exchange (RFC 4253 section 7.2).
	[Fact]
	public async Task OurClient_AsksForNewKeys()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		byte[] session = connection.SessionId.ToArray();

		for (int i = 0; i < 3; i++)
		{
			await connection.RequestKeyExchangeAsync(Token);
			await OurClient.AssertEchoesAsync(connection, LENGTH, Token);
		}

		Assert.Equal(3, client.HostKeys.ReExchanges);
		Assert.Equal(session, connection.SessionId.ToArray());
	}

	// Our client asks for new keys on its own after the data limit, while data is under way (RFC 4253 section 9).
	[Fact]
	public async Task OurClient_DataLimitOfOurs()
	{
		await using OurClient client = new(_server, static builder => builder.ConfigureTransport(static transport =>
			transport.UpdateLimits(InteropAlgorithms.OWNER, static limits => limits.ReExchangeDataLimit = 1024 * 1024)));
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);

		await OurClient.AssertEchoesAsync(connection, 4 * 1024 * 1024, Token);

		Assert.True(client.HostKeys.ReExchanges > 0, "No new keys were made.");
	}

	// Their server asks for new keys after every mebibyte, while data is under way both ways.
	[Fact]
	public async Task OurClient_DataLimitOfTheirs()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.REKEY_PORT, Token);

		await OurClient.AssertEchoesAsync(connection, 6 * 1024 * 1024, Token);

		Assert.True(client.HostKeys.ReExchanges > 0, "Their server made no new keys.");
	}

	// Their client, our server: each case leaves their client one name, so it cannot fall back.
	[Theory]
	[InlineData("ecdh-sha2-nistp256")]
	[InlineData("ecdh-sha2-nistp384")]
	[InlineData("ecdh-sha2-nistp521")]
	[InlineData("curve25519-sha256")]
	[InlineData("diffie-hellman-group14-sha256")]
	[InlineData("curve25519-sha256@libssh.org")]
	[InlineData("diffie-hellman-group16-sha512")]
	[InlineData("diffie-hellman-group18-sha512")]
	[InlineData("diffie-hellman-group-exchange-sha256")]
	[InlineData("diffie-hellman-group14-sha1")]
	[InlineData("diffie-hellman-group-exchange-sha1")]
	[InlineData("diffie-hellman-group1-sha1")]
	public async Task TheirClient_KeyExchange(string name)
	{
		SshNegotiatedAlgorithms used = await TheyConnectAndEchoAsync($"-o KexAlgorithms={name}");

		Assert.Equal(name, used.KeyExchange);
	}

	// Their client verifies the signature of our server with strict host key checking.
	[Theory]
	[InlineData("ecdsa-sha2-nistp256")]
	[InlineData("ecdsa-sha2-nistp384")]
	[InlineData("ecdsa-sha2-nistp521")]
	[InlineData("rsa-sha2-256")]
	[InlineData("rsa-sha2-512")]
	[InlineData("ssh-ed25519")]
	[InlineData("ssh-rsa")]
	public async Task TheirClient_HostKey(string name)
	{
		SshNegotiatedAlgorithms used = await TheyConnectAndEchoAsync($"-o HostKeyAlgorithms={name}");

		Assert.Equal(name, used.HostKey);
	}

	[Theory]
	[InlineData("aes256-gcm@openssh.com")]
	[InlineData("aes128-gcm@openssh.com")]
	[InlineData("aes256-ctr")]
	[InlineData("aes192-ctr")]
	[InlineData("aes128-ctr")]
	[InlineData("aes256-cbc")]
	[InlineData("aes192-cbc")]
	[InlineData("aes128-cbc")]
	[InlineData("3des-cbc")]
	public async Task TheirClient_Cipher(string name)
	{
		SshNegotiatedAlgorithms used = await TheyConnectAndEchoAsync($"-o Ciphers={name}");

		Assert.Equal(name, used.CipherClientToServer);
		Assert.Equal(name, used.CipherServerToClient);
	}

	[Theory]
	[InlineData("hmac-sha2-512")]
	[InlineData("hmac-sha2-256")]
	[InlineData("hmac-sha1")]
	[InlineData("hmac-sha1-96")]
	[InlineData("hmac-md5")]
	[InlineData("hmac-md5-96")]
	public async Task TheirClient_Mac(string name)
	{
		SshNegotiatedAlgorithms used = await TheyConnectAndEchoAsync($"-o Ciphers=aes128-ctr -o MACs={name}");

		Assert.Equal(name, used.MacClientToServer);
		Assert.Equal(name, used.MacServerToClient);
	}

	// The consumer sample's cipher with their client, in an exchange that needs no packet under 16 bytes.
	[Fact]
	public async Task TheirClient_ChaCha20Poly1305()
	{
		SshNegotiatedAlgorithms used = await TheyConnectAndEchoAsync("-o Ciphers=chacha20-poly1305@openssh.com");

		Assert.Equal("chacha20-poly1305@openssh.com", used.CipherClientToServer);
		Assert.Equal("chacha20-poly1305@openssh.com", used.CipherServerToClient);
	}

	// New keys under the same cipher. NEWKEYS is then a protected packet with a one byte payload, the smallest there is.
	[Fact]
	public async Task TheirClient_ChaCha20Poly1305_NewKeys()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		await client.AssertEchoesAsync("-o Ciphers=chacha20-poly1305@openssh.com -o RekeyLimit=1M", 4 * 1024 * 1024, Token);

		Assert.True(server.KeyExchanges > 1, "No new keys were made.");
	}

	[Fact]
	public async Task TheirClient_DelayedCompression()
	{
		SshNegotiatedAlgorithms used = await TheyConnectAndEchoAsync("-o Compression=yes");

		Assert.Equal("zlib@openssh.com", used.CompressionClientToServer);
		Assert.Equal("zlib@openssh.com", used.CompressionServerToClient);
	}

	[Fact]
	public async Task TheirClient_AlgorithmsOfAConsumer()
	{
		SshNegotiatedAlgorithms used = await TheyConnectAndEchoAsync(
			"-o KexAlgorithms=curve25519-sha256 -o HostKeyAlgorithms=ssh-ed25519 -o Ciphers=chacha20-poly1305@openssh.com");

		Assert.Equal(
			("curve25519-sha256", "ssh-ed25519", "chacha20-poly1305@openssh.com"),
			(used.KeyExchange, used.HostKey, used.CipherClientToServer));
	}

	// Their client offers strict key exchange; the counter mode case covers the packet numbers, before and after new keys.
	[Fact]
	public async Task TheirClient_StrictKeyExchange()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		await client.AssertEchoesAsync("-o Ciphers=aes256-ctr -o RekeyLimit=1M", 4 * 1024 * 1024, Token);

		TappedCarrier carrier = Assert.Single(server.Carriers, static carrier => carrier.CopySeen().Length > 0);
		Assert.Contains("kex-strict-c-v00@openssh.com", Encoding.Latin1.GetString(carrier.CopySeen()), StringComparison.Ordinal);
	}

	// Their client asks for new keys after every mebibyte.
	[Fact]
	public async Task TheirClient_DataLimitOfTheirs()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		await client.AssertEchoesAsync("-o Ciphers=aes256-gcm@openssh.com -o RekeyLimit=1M", 4 * 1024 * 1024, Token);

		Assert.True(server.KeyExchanges > 1, "No new keys were made.");
	}

	// Our server asks for new keys after its data limit.
	[Fact]
	public async Task TheirClient_DataLimitOfOurs()
	{
		await using OurServer server = await OurServer.StartAsync(
			static builder => builder.ConfigureTransport(static transport =>
				transport.UpdateLimits(InteropAlgorithms.OWNER, static limits => limits.ReExchangeDataLimit = 1024 * 1024)),
			Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		await client.AssertEchoesAsync("-o Ciphers=aes256-gcm@openssh.com", 4 * 1024 * 1024, Token);

		Assert.True(server.KeyExchanges > 1, "No new keys were made.");
	}

	public void Dispose() => _timeout.Dispose();

	private async Task<SshNegotiatedAlgorithms> ConnectAndEchoAsync(
		SshAlgorithmCategory category,
		string name,
		Action<ISshAlgorithmsBuilder>? also = null)
	{
		await using OurClient client = new(_server, builder => builder.ConfigureAlgorithms(algorithms =>
		{
			InteropAlgorithms.Prefer(algorithms, category, name);
			also?.Invoke(algorithms);
		}));
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);

		await OurClient.AssertEchoesAsync(connection, LENGTH, Token);

		return connection.Algorithms;
	}

	private async Task<SshNegotiatedAlgorithms> TheyConnectAndEchoAsync(string options)
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		await client.AssertEchoesAsync(options, LENGTH, Token);

		(_, ISshServerSession session) = Assert.Single(server.Commands);

		return session.Channel.Connection.Algorithms;
	}
}
