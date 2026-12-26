// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// The authority checks every proof against the session identifier of the exchange it ran and the user and service of the
/// request, so a protocol side cannot present a signature that was made for something else.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 sections 7 and 9; RFC 4253 section 7.2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForgedProofTests : IDisposable
{
	private const string USER = ClientPeer.USER;
	private const string OTHER = "somebody";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _key = TestKey.Ecdsa();

	public ForgedProofTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_key.Dispose();
		_timeout.Dispose();
	}

	// The control: the same key, signed for this connection, logs in.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-010")]
	public async Task SignatureForThisConnection_LogsIn()
	{
		await using AuthorityHarness harness = await StartAsync();

		Replies.Success(await harness.Client.PublicKeyAsync(USER, _key, Token));

		Assert.Equal(SshAuthorityState.LoggedIn, harness.Authority.State);
		Assert.Equal(USER, harness.Authority.User?.UserName);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-011")]
	public async Task SignatureMadeForAnotherConnection_IsRefused()
	{
		await using AuthorityHarness other = await StartAsync();
		await using AuthorityHarness harness = await StartAsync();
		byte[] replayed = Requests.PublicKey(other.Client.SessionId, USER, _key);

		Replies.Failure(await harness.Client.AuthenticateAsync(USER, "publickey", replayed, Token));

		AssertNobody(harness);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-012")]
	public async Task SignatureForAnotherUser_IsRefused()
	{
		await using AuthorityHarness harness = await StartAsync();
		byte[] proof = Requests.PublicKey(harness.Client.SessionId, OTHER, _key);

		Replies.Failure(await harness.Client.AuthenticateAsync(USER, "publickey", proof, Token));

		AssertNobody(harness);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-012")]
	public async Task SignatureForAnotherService_IsRefused()
	{
		await using AuthorityHarness harness = await StartAsync();
		byte[] proof = Requests.PublicKey(harness.Client.SessionId, USER, _key, "ssh-other");

		Replies.Failure(await harness.Client.AuthenticateAsync(USER, "publickey", proof, Token));

		AssertNobody(harness);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-013")]
	public async Task HostBasedSignatureMadeForAnotherConnection_IsRefused()
	{
		await using AuthorityHarness other = await StartAsync();
		await using AuthorityHarness harness = await StartAsync();
		byte[] replayed = Requests.HostBased(other.Client.SessionId, USER, _key, "client.example", USER);

		Replies.Failure(await harness.Client.AuthenticateAsync(USER, "hostbased", replayed, Token));

		AssertNobody(harness);
	}

	private static void AssertNobody(AuthorityHarness harness)
	{
		Assert.Equal(SshAuthorityState.BeforeLogin, harness.Authority.State);
		Assert.Null(harness.Authority.User);
	}

	private async Task<AuthorityHarness> StartAsync()
	{
		MemoryKeyStore keys = new MemoryKeyStore().With(USER, _key);
		AuthorityHarness harness = await AuthorityHarness.ConnectAsync(
			registry => new SshServerAuthenticationSettings
			{
				Methods =
				[
					new SshServerPublicKeyMethod(registry, new SshAuthorizedKeyVerifier(keys, TimeProvider.System)),
					new SshServerHostBasedMethod(registry, new HostRules(static _ => true)),
				],
			},
			Token);
		await harness.AuthenticateAsync(Token);

		return harness;
	}
}
