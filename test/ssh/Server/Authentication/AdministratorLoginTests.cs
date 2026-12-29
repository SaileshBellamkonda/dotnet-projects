// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>That <c>root</c>, or <c>Administrator</c> on Windows, cannot log in unless the settings allow it.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AdministratorLoginTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string PASSWORD = "correct-horse";
	private const string CODE = "123456";
	private const string HOST = "client.example.com";

	private static readonly string _administrator = OperatingSystem.IsWindows() ? "Administrator" : "root";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly PasswordStore _passwords = new PasswordStore().With(USER, PASSWORD).With(_administrator, PASSWORD);

	public AdministratorLoginTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_key.Dispose();
		_timeout.Dispose();
	}

	[Theory]
	[InlineData("password")]
	[InlineData("publickey")]
	[InlineData("hostbased")]
	[InlineData("keyboard-interactive")]
	[InlineData("none")]
	[InlineData("word")]
	[Trait("Case", "TC-POLICY-008")]
	public async Task Administrator_WithARightCredential_IsRefused(string method)
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer administrator = await ConnectAsync(host);
		await using ClientPeer other = await ConnectAsync(host);

		Replies.Failure(await AttemptAsync(administrator, method, _administrator));
		Replies.Success(await AttemptAsync(other, method, USER));
	}

	[Theory]
	[InlineData("password")]
	[InlineData("publickey")]
	[InlineData("hostbased")]
	[InlineData("keyboard-interactive")]
	[InlineData("none")]
	[InlineData("word")]
	[Trait("Case", "TC-POLICY-008")]
	public async Task Administrator_WhereTheSettingsAllowIt_LogsIn(string method)
	{
		await using ServerHost host = await StartAsync(builder =>
			builder.UpdateServerOptions(ServerHost.OWNER, options => options.AllowAdministratorLogin = true));
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Success(await AttemptAsync(peer, method, _administrator));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-008")]
	public async Task Administrator_HasNoCredentialChecked_SoNoAnswerTellsARightOneFromAWrongOne()
	{
		_passwords.Expired[_administrator] = true;
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.PasswordAsync(_administrator, PASSWORD, Token));
		Replies.Failure(await peer.PasswordAsync(_administrator, "wrong", Token));
		Replies.Failure(await peer.AuthenticateAsync(_administrator, "password", Requests.PasswordChange(PASSWORD, "another-horse"), Token));
		Replies.Failure(await peer.AuthenticateAsync(_administrator, "publickey", Requests.Query(_key), Token));

		Assert.Empty(_passwords.Attempts);
		Assert.Equal(PASSWORD, _passwords.Passwords[_administrator]);
	}

	// What was found out about one name says nothing of the next on the same connection.
	[Fact]
	[Trait("Case", "TC-POLICY-008")]
	public async Task Administrator_NamedAfterAnotherUser_IsStillRefused_AndTheOtherStillLogsIn()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		Replies.Failure(await peer.PasswordAsync(USER, "wrong", Token));
		Replies.Failure(await peer.PasswordAsync(_administrator, PASSWORD, Token));
		Replies.Success(await peer.PasswordAsync(USER, PASSWORD, Token));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-008")]
	public async Task Administrator_InASequence_NeverGetsAPartialSuccess()
	{
		await using ServerHost host = await StartAsync(builder => builder.Requiring(Requirements.Sequence("password", "publickey")));
		await using ClientPeer administrator = await ConnectAsync(host);
		await using ClientPeer other = await ConnectAsync(host);

		Replies.Failure(await administrator.PasswordAsync(_administrator, PASSWORD, Token));
		Replies.Failure(await other.PasswordAsync(USER, PASSWORD, Token), partialSuccess: true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-POLICY-008")]
	public async Task Administrator_NamedByAMethodWhereTheRequestNamesNobody_IsRefused(bool administrator)
	{
		await using ServerHost host = await StartAsync(named: administrator ? _administrator : USER);
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await peer.AuthenticateAsync(string.Empty, "naming", [], Token);

		Assert.Equal(administrator ? SshMessageNumbers.USERAUTH_FAILURE : SshMessageNumbers.USERAUTH_SUCCESS, answer.Number);
	}

	private Task<ServerHost> StartAsync(Action<ISshServerBuilder>? configure = null, string? named = null) => AuthServer.StartAsync(Token, builder =>
	{
		builder.WithPasswords(_passwords).WithKeys(new MemoryKeyStore().With(USER, _key).With(_administrator, _key));
		builder.UseHostBasedVerifier(ServerHost.OWNER, new HostRules(static _ => true));
		builder.UseInteractiveAuthenticator(ServerHost.OWNER, Prompter.Code(CODE));
		builder.AddAuthenticationMethod(ServerHost.OWNER, new Naming(named));
		builder.Requiring(new AnyOrNone());
		configure?.Invoke(builder);
	});

	private Task<ClientPeer> ConnectAsync(ServerHost host) => ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

	// One attempt with a credential the verifier of the method accepts.
	private async Task<SshMessage> AttemptAsync(ClientPeer peer, string method, string user)
	{
		switch (method)
		{
			case "password":
				return await peer.PasswordAsync(user, PASSWORD, Token);

			case "publickey":
				return await peer.PublicKeyAsync(user, _key, Token);

			case "hostbased":
				return await peer.AuthenticateAsync(user, method, Requests.HostBased(peer.SessionId, user, _key, HOST, user), Token);

			case "keyboard-interactive":
				SshMessage asked = await peer.AuthenticateAsync(user, method, Requests.Interactive(), Token);

				if (asked.Number != Replies.INFORMATION_REQUEST)
				{
					return asked;
				}

				await peer.Transport.SendAsync(SshAuthenticationMessages.InformationResponse([CODE.ToCharArray()]), Token);

				return await peer.ReceiveAsync(Token);

			case "word":
				return await peer.AuthenticateAsync(user, "naming", [], Token);

			default:
				return await peer.AuthenticateAsync(user, method, [], Token);
		}
	}

	// A method of a consumer that accepts whoever asks, and names the user itself where it was given one to name.
	private sealed class Naming(string? named) : ISshServerAuthenticationMethod
	{
		public string Name => "naming";

		public SshTransportProtections RequiredProtection => SshTransportProtections.None;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
			ISshServerAuthenticationContext context,
			CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted, UserName = named });
	}

	// Any one method is enough, and so is none at all.
	private sealed class AnyOrNone : ISshAuthenticationPolicy
	{
		public ValueTask<SshAuthenticationRequirement> GetRequirementAsync(
			string userName,
			System.Net.EndPoint? remoteEndPoint,
			CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshAuthenticationRequirement
			{
				AllowsNone = true,
				Sequences = [["password"], ["publickey"], ["hostbased"], ["keyboard-interactive"], ["naming"]],
			});
	}
}
