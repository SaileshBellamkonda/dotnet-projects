// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;

#pragma warning disable GBSSH007 // The proof of host keys serves the experimental rotation hook.

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// The protocol side chooses neither what an authentication is judged by nor what a host key signs, and gets nothing that
/// signs.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 4; draft-ietf-sshm-hostkey-update-02 sections 2.2 and 2.2.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthorityInputTests : IDisposable
{
	private const string USER = ClientPeer.USER;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuthorityInputTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	// The conversation is all the protocol side gives: messages, and no fact a decision rests on.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-024")]
	public void Conversation_CarriesMessagesOnly()
	{
		IEnumerable<string> members = typeof(ISshAuthorityConversation).GetMembers().Select(static member => member.Name);

		Assert.Equal(
			["AcceptServiceAsync", "Closed", "DisconnectAsync", "ReceiveAsync", "SendAsync", "get_Closed"],
			members.Order(StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-025")]
	public async Task Method_SeesTheAddressAndProtectionOfTheAuthority()
	{
		SeeingMethod method = new();
		await using AuthorityHarness harness = await AuthorityHarness.ConnectAsync(
			_ => new SshServerAuthenticationSettings { Methods = [method] }, Token);
		await harness.AuthenticateAsync(Token);

		Replies.Success(await harness.Client.AuthenticateAsync(USER, method.Name, [], Token));

		Assert.Equal(Doubles.AuthenticationSession.Source, method.RemoteEndPoint);
		Assert.Equal(Doubles.AuthenticationSession.Source, harness.Authority.User?.RemoteEndPoint);
		Assert.Equal(harness.Server.Protection, method.Protection);
		Assert.Equal(SshTransportProtections.Confidentiality | SshTransportProtections.Integrity, method.Protection);
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-032")]
	public async Task HostKeyProof_IsSignedOverTheSessionOfTheAuthority()
	{
		await using AuthorityHarness harness = await LoggedInAsync();

		IReadOnlyList<ReadOnlyMemory<byte>>? signatures = await harness.Authority.ProveAsync(
			SshHostKeyProofForm.Standard, [harness.HostKey.Blob], Token);

		byte[] data = new PeerDataWriter()
			.WriteString("hostkeys-prove-0")
			.WriteString(harness.Client.SessionId.Span)
			.WriteString(harness.HostKey.Blob.Span)
			.ToArray();
		Assert.True(harness.Registry.PublicKeyAlgorithms.TryGet("ecdsa-sha2-nistp256", out ISshPublicKeyAlgorithm? algorithm));
		Assert.True(algorithm.Verify(harness.HostKey, data, Assert.Single(signatures!).Span));
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-033")]
	public async Task HostKeyProof_OfAnotherKeyOrBeforeLogin_IsRefused()
	{
		await using AuthorityHarness waiting = await AuthorityHarness.ConnectAsync(
			static _ => new SshServerAuthenticationSettings { Methods = [] }, Token);
		await using AuthorityHarness harness = await LoggedInAsync();
		using TestKey other = TestKey.Ecdsa();

		Assert.Null(await waiting.Authority.ProveAsync(SshHostKeyProofForm.Standard, [waiting.HostKey.Blob], Token));
		Assert.Null(await harness.Authority.ProveAsync(SshHostKeyProofForm.Standard, [other.Blob], Token));
		Assert.Null(await harness.Authority.ProveAsync(SshHostKeyProofForm.Standard, [harness.HostKey.Blob, harness.HostKey.Blob], Token));
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-034")]
	public void Hook_IsGivenNothingThatSigns()
	{
		IEnumerable<Type> given = typeof(SshServerConnectionSetup).GetProperties().Select(static property => property.PropertyType);

		Assert.Equal([typeof(IReadOnlyList<SshPublicKey>), typeof(ISshHostKeyProver)], given);
		Assert.DoesNotContain(
			typeof(ISshServerAuthority).GetProperties(),
			static property => property.PropertyType.ToString().Contains(nameof(ISshSigner), StringComparison.Ordinal));
	}

	private async Task<AuthorityHarness> LoggedInAsync()
	{
		SeeingMethod method = new();
		AuthorityHarness harness = await AuthorityHarness.ConnectAsync(
			_ => new SshServerAuthenticationSettings { Methods = [method] }, Token);
		await harness.AuthenticateAsync(Token);
		Replies.Success(await harness.Client.AuthenticateAsync(USER, method.Name, [], Token));

		return harness;
	}

	// Lets anybody in and notes what it was told of the connection.
	private sealed class SeeingMethod : ISshServerAuthenticationMethod
	{
		public string Name => "seeing";

		public SshTransportProtections RequiredProtection => SshTransportProtections.Integrity;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public EndPoint? RemoteEndPoint { get; private set; }

		public SshTransportProtections Protection { get; private set; }

		public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
			ISshServerAuthenticationContext context,
			CancellationToken cancellationToken = default)
		{
			RemoteEndPoint = context.RemoteEndPoint;
			Protection = context.Protection;

			return ValueTask.FromResult(new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted });
		}
	}
}
