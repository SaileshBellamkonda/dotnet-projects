// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// The authority alone moves a connection to logged in, after every required method and the audit of the login, and takes
/// no request out of state.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 sections 5 and 5.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LoginStateTests : IDisposable
{
	private const string USER = ClientPeer.USER;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _key = TestKey.Ecdsa();

	public LoginStateTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_key.Dispose();
		_timeout.Dispose();
	}

	// Neither a list of methods nor a query of a key that would be accepted proves anything.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-019")]
	public async Task RequestsWithoutProof_LogNobodyIn()
	{
		await using AuthorityHarness harness = await StartAsync();

		Replies.Failure(await harness.Client.AuthenticateAsync(USER, "none", [], Token));
		SshMessage answer = await harness.Client.AuthenticateAsync(USER, "publickey", Requests.Query(_key), Token);

		Assert.Equal(Replies.PUBLIC_KEY_OK, answer.Number);
		AssertNobody(harness);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-020")]
	public async Task SkippedRequiredMethod_LogsNobodyIn()
	{
		await using AuthorityHarness harness = await StartAsync(Requirements.Sequence("publickey", "password"));

		Replies.Failure(await harness.Client.PasswordAsync(USER, "secret", Token));
		AssertNobody(harness);
		Replies.Failure(await harness.Client.PublicKeyAsync(USER, _key, Token), partialSuccess: true);
		AssertNobody(harness);
		Replies.Success(await harness.Client.PasswordAsync(USER, "secret", Token));

		Assert.Equal(SshAuthorityState.LoggedIn, harness.Authority.State);
		Assert.Equal(["publickey", "password"], harness.Authority.User?.Methods);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-021")]
	public async Task LoginThatAuditCannotRecord_IsRefused()
	{
		await using AuthorityHarness harness = await StartAsync(audit: new RefusingAudit());

		await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
		{
			_ = await harness.Client.PasswordAsync(USER, "secret", Token);
			_ = await harness.Login;
		});
		await Assert.ThrowsAsync<SshDisconnectedException>(() => harness.Login);

		AssertNobody(harness);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-022")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public async Task Authenticate_BeforeTheKeyExchange_IsOutOfState()
	{
		await using AuthorityHarness connected = await StartAsync();
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		using SshInProcessAuthority authority = new(
			new SshServerAuthentication(new SshServerAuthenticationSettings { Methods = [] }),
			new SshServerTransportOptions { Registry = connected.Registry, HostKeys = [hostKey] },
			reportedRemoteEndPoint: null,
			audit: null);

		await Assert.ThrowsAsync<InvalidOperationException>(() => authority.AuthenticateAsync(connected.Conversation, loggedIn: null, Token));
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-022")]
	public async Task Authenticate_ASecondTime_IsOutOfState()
	{
		await using AuthorityHarness harness = await StartAsync();
		Replies.Success(await harness.Client.PasswordAsync(USER, "secret", Token));

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => harness.Authority.AuthenticateAsync(harness.Conversation, loggedIn: null, Token));
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-023")]
	public async Task ClosingConnection_TakesNoLogin()
	{
		await using AuthorityHarness harness = await StartAsync();
		harness.Authority.Close();

		await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
		{
			_ = await harness.Client.PasswordAsync(USER, "secret", Token);
			_ = await harness.Login;
		});

		Assert.Equal(SshAuthorityState.Closing, harness.Authority.State);
		Assert.Null(harness.Authority.User);
	}

	private static void AssertNobody(AuthorityHarness harness)
	{
		Assert.Equal(SshAuthorityState.BeforeLogin, harness.Authority.State);
		Assert.Null(harness.Authority.User);
	}

	private async Task<AuthorityHarness> StartAsync(ISshAuthenticationPolicy? policy = null, ISshAuditRecorder? audit = null)
	{
		MemoryKeyStore keys = new MemoryKeyStore().With(USER, _key);
		PasswordStore passwords = new PasswordStore().With(USER, "secret");
		AuthorityHarness harness = await AuthorityHarness.ConnectAsync(
			registry => new SshServerAuthenticationSettings
			{
				Methods =
				[
					new SshServerPublicKeyMethod(registry, new SshAuthorizedKeyVerifier(keys, TimeProvider.System)),
					new SshServerPasswordMethod(passwords, policy),
				],
				Policy = policy,
			},
			Token,
			audit);
		await harness.AuthenticateAsync(Token);

		return harness;
	}

	private sealed class RefusingAudit : ISshAuditRecorder
	{
		public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
	}
}
