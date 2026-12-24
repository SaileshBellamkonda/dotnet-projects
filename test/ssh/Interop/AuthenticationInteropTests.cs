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
/// User authentication against OpenSSH in both directions: public keys of each type, password, keyboard-interactive,
/// host-based, two methods in a row, and the refusals.
/// </summary>
/// <remarks>
/// <para>
/// Host-based authentication runs with our client alone: the image has no program that would let their client sign with
/// a host key.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5, 7, 8 and 9; RFC 4256; RFC 8308 section 3.1; RFC 8332 section 3; RFC 8709 section 4.
/// </para>
/// </remarks>
[Collection(nameof(OpenSshServerCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthenticationInteropTests : IDisposable
{
	private readonly OpenSshServerFixture _server;
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuthenticationInteropTests(OpenSshServerFixture server)
	{
		ArgumentNullException.ThrowIfNull(server);
		_server = server;
		_ = server.RequireContainer();
		_timeout.CancelAfter(TimeSpan.FromMinutes(2));
	}

	private CancellationToken Token => _timeout.Token;

	// Our client signs with a key of each type, and their server accepts the signature (RFC 4252 section 7).
	[Theory]
	[InlineData("ecdsa-sha2-nistp256")]
	[InlineData("ecdsa-sha2-nistp384")]
	[InlineData("ecdsa-sha2-nistp521")]
	[InlineData("ssh-rsa")]
	[InlineData("ssh-ed25519")]
	public async Task OurClient_PublicKey(string keyType)
	{
		await AssertLetsUsInAsync(OpenSshServerFixture.SERVER_PORT, new SshPublicKeyAuthenticationMethod(_server.UserKeyOf(keyType)));
	}

	// One RSA key under each of its SHA-2 signature names (RFC 8332 section 3).
	[Theory]
	[InlineData("rsa-sha2-256")]
	[InlineData("rsa-sha2-512")]
	public async Task OurClient_RsaSignature(string algorithm)
	{
		OneAlgorithm signer = new(_server.UserKeyOf("ssh-rsa"), algorithm);

		await AssertLetsUsInAsync(OpenSshServerFixture.SERVER_PORT, new SshPublicKeyAuthenticationMethod(signer));
	}

	// The password method (RFC 4252 section 8).
	[Fact]
	public async Task OurClient_Password()
	{
		await AssertLetsUsInAsync(OpenSshServerFixture.SERVER_PORT, new SshPasswordAuthenticationMethod(new Answer(_server.Password)));
	}

	// Their server asks for the password as a question (RFC 4256 sections 3.2 and 3.4).
	[Fact]
	public async Task OurClient_KeyboardInteractive()
	{
		await AssertLetsUsInAsync(OpenSshServerFixture.SERVER_PORT, new SshKeyboardInteractiveAuthenticationMethod(new Answer(_server.Password)));
	}

	// Their server takes the word of a host it knows about who the user is (RFC 4252 section 9).
	[Fact]
	public async Task OurClient_HostBased()
	{
		SshHostBasedAuthenticationMethod method = new(_server.ClientHostKey, OpenSshServerFixture.CLIENT_HOST_NAME, OpenSshServerFixture.USER_NAME);

		await AssertLetsUsInAsync(OpenSshServerFixture.SERVER_PORT, method);
	}

	// The same key under the name of a host their server does not trust is not a login.
	[Fact]
	public async Task OurClient_HostBased_FromAnUnknownHost()
	{
		SshHostBasedAuthenticationMethod method = new(_server.ClientHostKey, "stranger.interop.test", OpenSshServerFixture.USER_NAME);

		await AssertRefusesUsAsync(OpenSshServerFixture.SERVER_PORT, method);
	}

	// Their server takes a public key, says that more is needed, and then takes the password (RFC 4252 section 5.1).
	[Fact]
	public async Task OurClient_PublicKeyThenPassword()
	{
		await AssertLetsUsInAsync(
			OpenSshServerFixture.TWO_METHOD_PORT,
			new SshPublicKeyAuthenticationMethod(_server.UserKey),
			new SshPasswordAuthenticationMethod(new Answer(_server.Password)));
	}

	// The first of two methods alone is not a login.
	[Fact]
	public async Task OurClient_PublicKeyAlone_WhereTwoAreNeeded()
	{
		await AssertRefusesUsAsync(OpenSshServerFixture.TWO_METHOD_PORT, new SshPublicKeyAuthenticationMethod(_server.UserKey));
	}

	[Fact]
	public async Task OurClient_WrongPassword()
	{
		await AssertRefusesUsAsync(OpenSshServerFixture.SERVER_PORT, new SshPasswordAuthenticationMethod(new Answer("not-the-password")));
	}

	[Fact]
	public async Task OurClient_UnknownKey()
	{
		using ISshPrivateKey stranger = Protocol.Keys.SshEcdsaKeyType.NistP256.Generate();

		await AssertRefusesUsAsync(OpenSshServerFixture.SERVER_PORT, new SshPublicKeyAuthenticationMethod(stranger));
	}

	// A server whose key is not the pinned one is left before any credential is sent (RFC 4251 section 4.1).
	[Fact]
	public async Task OurClient_HostKeyThatIsNotTheirs()
	{
		using ISshPrivateKey other = Protocol.Keys.SshEcdsaKeyType.NistP256.Generate();
		Answer password = new(_server.Password);
		await using OurClient client = new(_server, trusted: [other.PublicKey]);

		await Assert.ThrowsAnyAsync<SshHostKeyException>(() =>
			client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token, new SshPasswordAuthenticationMethod(password)));

		Assert.Equal(0, password.Asked);
	}

	// Their client signs with a key that its own generator made, and our server accepts it.
	[Theory]
	[InlineData("-t ecdsa -b 256", "")]
	[InlineData("-t ecdsa -b 384", "")]
	[InlineData("-t ecdsa -b 521", "")]
	[InlineData("-t ed25519", "")]
	[InlineData("-t rsa -b 3072", "-o PubkeyAcceptedAlgorithms=rsa-sha2-256")]
	[InlineData("-t rsa -b 3072", "-o PubkeyAcceptedAlgorithms=rsa-sha2-512")]
	public async Task TheirClient_PublicKey(string keyOptions, string options)
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token, keyOptions);

		(string output, long exitCode, string error) = await client.RunAsync(client.Ssh(options, OurServer.TERMINAL), Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		Assert.Equal("none", output);
		(_, ISshServerSession session) = Assert.Single(server.Commands);
		Assert.Equal(["publickey"], session.User.Methods);
	}

	// The password method and keyboard-interactive as their client speaks them.
	[Theory]
	[InlineData("password")]
	[InlineData("keyboard-interactive")]
	public async Task TheirClient_Secret(string method)
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token, allow: false);

		(_, long exitCode, string error) = await client.RunAsync(
			client.Ssh(OpenSshClient.Ask(method), OurServer.TERMINAL),
			Token,
			server.Password);

		OpenSshClient.AssertSucceeded(exitCode, error);
		(_, ISshServerSession session) = Assert.Single(server.Commands);
		Assert.Equal([method], session.User.Methods);
	}

	// Their client ends with status 255 for every failure, so its message is what shows that the login was refused, and
	// our server has run nothing.
	[Theory]
	[InlineData("password")]
	[InlineData("keyboard-interactive")]
	public async Task TheirClient_WrongSecret(string method)
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token, allow: false);

		(_, long exitCode, string error) = await client.RunAsync(client.Ssh(OpenSshClient.Ask(method), OurServer.TERMINAL), Token, "not-the-answer");

		AssertRefused(exitCode, error);
		Assert.Empty(server.Commands);
	}

	[Fact]
	public async Task TheirClient_UnknownKey()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token, allow: false);

		(_, long exitCode, string error) = await client.RunAsync(client.Ssh(string.Empty, OurServer.TERMINAL), Token);

		AssertRefused(exitCode, error);
		Assert.Empty(server.Commands);
	}

	public void Dispose() => _timeout.Dispose();

	// What their client writes when the server took none of the methods it tried (observed; RFC 4252 section 5.1).
	private static void AssertRefused(long exitCode, string error)
	{
		Assert.Equal(255, exitCode);
		Assert.Contains("Permission denied (", error, StringComparison.Ordinal);
	}

	private async Task AssertLetsUsInAsync(ushort port, params ISshClientAuthenticationMethod[] methods)
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(port, Token, methods);

		(byte[] output, _, SshSessionExit exit) = await OurClient.RunAsync(connection, "id -un", ReadOnlyMemory<byte>.Empty, Token);

		Assert.Equal(0u, exit.ExitStatus);
		Assert.Equal(OpenSshServerFixture.USER_NAME, Encoding.ASCII.GetString(output).Trim());
	}

	private async Task AssertRefusesUsAsync(ushort port, ISshClientAuthenticationMethod method)
	{
		await using OurClient client = new(_server);

		await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(port, Token, method));
	}

	// Gives one answer to a password request or to every question.
	private sealed class Answer(string text) : ISshPasswordProvider, ISshPromptHandler
	{
		public int Asked { get; private set; }

		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default)
		{
			Asked++;

			return ValueTask.FromResult<char[]?>(text.ToCharArray());
		}

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);

		public ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<char[]>?>([.. request.Round.Prompts.Select(_ => text.ToCharArray())]);
	}

	// A key that offers one of its signature algorithms.
	private sealed class OneAlgorithm(ISshSigner key, string algorithm) : ISshSigner
	{
		public SshPublicKey PublicKey => key.PublicKey;

		public IReadOnlyList<string> Algorithms { get; } = [algorithm];

		public ValueTask<ReadOnlyMemory<byte>> SignAsync(string name, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			key.SignAsync(name, data, cancellationToken);
	}
}
