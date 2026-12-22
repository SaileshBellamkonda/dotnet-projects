// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class MultiMethodServerTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string PASSWORD = "correct-horse";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _first = TestKey.Ecdsa();
	private readonly TestKey _second = TestKey.Ecdsa();
	private readonly PasswordStore _passwords = new PasswordStore().With(USER, PASSWORD);
	private readonly MemoryKeyStore _keys = new();

	public MultiMethodServerTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(20));
		_keys.With(USER, _first, _second);
	}

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_first.Dispose();
		_second.Dispose();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-020")]
	public async Task TwoKeysRequired_FirstIsPartialAndSecondSucceeds()
	{
		await using ServerHost host = await StartAsync(Requirements.Sequence("publickey", "publickey"));
		await using ClientPeer peer = await ConnectAsync(host);

		SshAuthenticationFailure partial = Replies.Failure(await peer.PublicKeyAsync(USER, _first, Token), partialSuccess: true);

		Assert.Contains("publickey", partial.Methods);
		Replies.Success(await peer.PublicKeyAsync(USER, _second, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-021")]
	public async Task TwoKeysRequired_TheSameKeyAgain_DoesNotComplete()
	{
		await using ServerHost host = await StartAsync(Requirements.Sequence("publickey", "publickey"));
		await using ClientPeer peer = await ConnectAsync(host);
		Replies.Failure(await peer.PublicKeyAsync(USER, _first, Token), partialSuccess: true);

		SshMessage again = await peer.PublicKeyAsync(USER, _first, Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, again.Number);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-046")]
	public async Task TwoKeysRequired_SendsOneSuccessAfterTheSecond()
	{
		await using ServerHost host = await StartAsync(Requirements.Sequence("publickey", "publickey"));
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.PublicKeyAsync(USER, _first, Token), partialSuccess: true);
		Assert.Null(Assert.Single(host.Connections.List()).User);
		Replies.Success(await peer.PublicKeyAsync(USER, _second, Token));

		await Replies.NothingPendingAsync(peer, Token);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-029")]
	public async Task AnotherUserName_DiscardsThePartialSuccess()
	{
		_keys.With("bob", _first);
		_passwords.With("bob", PASSWORD);
		await using ServerHost host = await StartAsync(Requirements.Sequence("publickey", "password"));
		await using ClientPeer peer = await ConnectAsync(host);
		Replies.Failure(await peer.PublicKeyAsync(USER, _first, Token), partialSuccess: true);

		SshMessage answer = await peer.PasswordAsync("bob", PASSWORD, Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-030")]
	public async Task AnotherServiceName_DiscardsThePartialSuccess()
	{
		await using ServerHost host = await StartAsync(Requirements.Sequence("publickey", "password"));
		await using ClientPeer peer = await ConnectAsync(host);
		Replies.Failure(await peer.PublicKeyAsync(USER, _first, Token), partialSuccess: true);

		await peer.SendRequestAsync(USER, "password", Requests.Password(PASSWORD), Token, "no-such-service");
		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, (await peer.ReceiveAsync(Token)).Number);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, (await peer.PasswordAsync(USER, PASSWORD, Token)).Number);
		Replies.Failure(await peer.PublicKeyAsync(USER, _first, Token), partialSuccess: true);
		Replies.Success(await peer.PasswordAsync(USER, PASSWORD, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-033")]
	public async Task NewRequest_WhileAnExchangeWaits_IsTheOnlyOneAnswered()
	{
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder
			.WithKeys(_keys)
			.UseInteractiveAuthenticator(ServerHost.OWNER, Prompter.Code("123456")));
		await using ClientPeer peer = await ConnectAsync(host);
		SshMessage prompt = await peer.AuthenticateAsync(USER, "keyboard-interactive", Requests.Interactive(), Token);
		Assert.Equal(Replies.INFORMATION_REQUEST, prompt.Number);

		Replies.Success(await peer.PublicKeyAsync(USER, _first, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-003")]
	public async Task KeyThenPassword_IsPartialThenSuccess()
	{
		await using ServerHost host = await StartAsync(Requirements.Sequence("publickey", "password"));
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.PublicKeyAsync(USER, _first, Token), partialSuccess: true);

		Replies.Success(await peer.PasswordAsync(USER, PASSWORD, Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-015")]
	public async Task PasswordChange_WithAKeyStillNeeded_IsPartial()
	{
		_passwords.Expired[USER] = true;
		await using ServerHost host = await StartAsync(Requirements.Sequence("password", "publickey"));
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(
			await peer.AuthenticateAsync(USER, "password", Requests.PasswordChange(PASSWORD, "another-horse"), Token),
			partialSuccess: true);

		Assert.Equal("another-horse", _passwords.Passwords[USER]);
		Replies.Success(await peer.PublicKeyAsync(USER, _first, Token));
	}

	private Task<ServerHost> StartAsync(Requirements policy) =>
		AuthServer.StartAsync(Token, builder => builder.WithKeys(_keys).WithPasswords(_passwords).Requiring(policy));

	private Task<ClientPeer> ConnectAsync(ServerHost host) => ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
}
