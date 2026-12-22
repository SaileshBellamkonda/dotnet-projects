// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>What our client sends for the <c>publickey</c> method (RFC 4252 section 7 and RFC 8332).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublicKeyClientTests : IDisposable
{
	private const string SHA512 = "rsa-sha2-512";
	private const string SHA256 = "rsa-sha2-256";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PublicKeyClientTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-001")]
	public async Task Key_IsQueried_ThenSignedWithTheSessionIdentifier()
	{
		SignerDouble signer = new();
		AuthenticationContextDouble context = new(AuthenticationWire.KeyAccepted("ssh-ed25519", signer.PublicKey.Blob), AuthenticationWire.Success());
		SshPublicKeyAuthenticationMethod method = new(signer);

		await method.AuthenticateAsync(context, Token);

		Assert.Equal(2, context.Requests.Count);
		(bool IsSigned, string Algorithm, byte[] Key, byte[] Signature) query = AuthenticationWire.PublicKey(context.Requests[0]);
		(bool IsSigned, string Algorithm, byte[] Key, byte[] Signature) request = AuthenticationWire.PublicKey(context.Requests[1]);
		Assert.False(query.IsSigned);
		Assert.True(request.IsSigned);
		Assert.Equal("ssh-ed25519", query.Algorithm);
		Assert.Equal(query.Algorithm, request.Algorithm);
		Assert.Equal(signer.PublicKey.Blob.ToArray(), query.Key);
		Assert.Equal(query.Key, request.Key);
		(string _, byte[] data, byte[] _) = Assert.Single(signer.Signed);
		byte[] expected = new PeerDataWriter()
			.WriteString(context.SessionId.Span)
			.WriteByte(AuthenticationWire.REQUEST)
			.WriteString(context.UserName)
			.WriteString(context.ServiceName)
			.WriteString("publickey")
			.WriteBoolean(true)
			.WriteString("ssh-ed25519")
			.WriteString(signer.PublicKey.Blob.Span)
			.ToArray();
		Assert.Equal(expected, data);
	}

	[Theory]
	[InlineData("rsa-sha2-512,rsa-sha2-256", SHA512)]
	[InlineData("rsa-sha2-256", SHA256)]
	[Trait("Case", "TC-AUTHCLIENT-002")]
	public async Task RsaSignatureName_FollowsServerSigAlgs(string serverSigAlgs, string expected)
	{
		SignerDouble signer = new("ssh-rsa", SHA512, SHA256);
		AuthenticationContextDouble context = new(AuthenticationWire.KeyAccepted(expected, signer.PublicKey.Blob), AuthenticationWire.Success())
		{
			PeerExtensions = new Dictionary<string, ReadOnlyMemory<byte>> { ["server-sig-algs"] = Encoding.ASCII.GetBytes(serverSigAlgs) },
		};
		SshPublicKeyAuthenticationMethod method = new(signer);

		await method.AuthenticateAsync(context, Token);

		Assert.Equal(expected, AuthenticationWire.PublicKey(context.Requests[^1]).Algorithm);
		Assert.Equal(expected, Assert.Single(signer.Signed).Algorithm);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-039")]
	public async Task WithoutServerAuthentication_NoKeyIsOffered()
	{
		SignerDouble signer = new();
		AuthenticationContextDouble context = new()
		{
			Protection = SshTransportProtections.Confidentiality | SshTransportProtections.Integrity,
		};
		SshPublicKeyAuthenticationMethod method = new(signer);

		await context.RunAsync(method, Token);

		Assert.Equal(SshTransportProtections.ServerAuthentication, method.RequiredProtection);
		Assert.Empty(context.Requests);
		Assert.Empty(signer.Signed);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-003")]
	public async Task WithoutServerSigAlgs_SshRsaIsNeverUsed()
	{
		SignerDouble signer = new("ssh-rsa", SHA512, SHA256, "ssh-rsa");
		AuthenticationContextDouble context = new(AuthenticationWire.KeyAccepted(SHA512, signer.PublicKey.Blob))
		{
			Afterwards = AuthenticationWire.Failure("publickey"),
		};
		SshPublicKeyAuthenticationMethod method = new(signer);

		await context.RunAsync(method, Token);

		Assert.Equal(SHA512, AuthenticationWire.PublicKey(context.Requests[0]).Algorithm);
		Assert.Equal(SHA512, signer.Signed[0].Algorithm);
		Assert.DoesNotContain(context.Requests, static fields => AuthenticationWire.PublicKey(fields).Algorithm == "ssh-rsa");
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-004")]
	public async Task SignatureOfTheSigner_IsSentAsItIs()
	{
		SignerDouble signer = new();
		AuthenticationContextDouble context = new(AuthenticationWire.KeyAccepted("ssh-ed25519", signer.PublicKey.Blob), AuthenticationWire.Success());
		SshPublicKeyAuthenticationMethod method = new(signer);

		await method.AuthenticateAsync(context, Token);

		(string algorithm, byte[] _, byte[] signature) = Assert.Single(signer.Signed);
		Assert.Equal("ssh-ed25519", algorithm);
		Assert.Equal(signature, AuthenticationWire.PublicKey(context.Requests[^1]).Signature);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-005")]
	public async Task CancelledSigner_EndsWithCancellation_AndSendsNoSignedRequest()
	{
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
		SignerDouble signer = new()
		{
			BeforeSigning = async token =>
			{
				await caller.CancelAsync();
				await Task.Delay(Timeout.Infinite, token);
			},
		};
		AuthenticationContextDouble context = new(AuthenticationWire.KeyAccepted("ssh-ed25519", signer.PublicKey.Blob));
		SshPublicKeyAuthenticationMethod method = new(signer);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => method.AuthenticateAsync(context, caller.Token).AsTask());

		Assert.DoesNotContain(context.Requests, static fields => AuthenticationWire.PublicKey(fields).IsSigned);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-006")]
	public async Task EveryKey_WaitsForTheAnswerBeforeTheNext()
	{
		SignerDouble first = new();
		SignerDouble second = new();
		SignerDouble third = new();
		AuthenticationContextDouble context = new() { Afterwards = AuthenticationWire.Failure("publickey") };
		SshPublicKeyAuthenticationMethod method = new(first, second, third);

		await context.RunAsync(method, Token);

		Assert.Equal(0, context.RequestsBeforeAnAnswer);
		Assert.Equal(
			[first.PublicKey.Blob.ToArray(), second.PublicKey.Blob.ToArray(), third.PublicKey.Blob.ToArray()],
			context.Requests.Select(static fields => AuthenticationWire.PublicKey(fields).Key));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-007")]
	public async Task Number60_IsReadAsTheAnswerToAQuery()
	{
		SignerDouble signer = new();
		AuthenticationContextDouble context = new(AuthenticationWire.Questions("Verify", "Enter your code", ("Code: ", 0)));
		SshPublicKeyAuthenticationMethod method = new(signer);

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => method.AuthenticateAsync(context, Token).AsTask());

		Assert.Equal(SshDisconnectReason.ProtocolError, failure.DisconnectReason);
		Assert.Empty(signer.Signed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHCLIENT-008")]
	public async Task AcceptedKeyThatWasNotOffered_EndsTheConnection(bool otherBlob)
	{
		SignerDouble signer = new();
		SignerDouble other = new();
		SshAuthenticationReply answer = otherBlob
			? AuthenticationWire.KeyAccepted("ssh-ed25519", other.PublicKey.Blob)
			: AuthenticationWire.KeyAccepted("ecdsa-sha2-nistp256", signer.PublicKey.Blob);
		AuthenticationContextDouble context = new(answer);
		SshPublicKeyAuthenticationMethod method = new(signer);

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => method.AuthenticateAsync(context, Token).AsTask());

		Assert.Equal(SshDisconnectReason.ProtocolError, failure.DisconnectReason);
		Assert.Empty(signer.Signed);
		Assert.Single(context.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-005")]
	public async Task FailingSigner_IsPassedOver_ForTheNextKey()
	{
		SignerDouble broken = new() { Failure = new InvalidOperationException("The device is gone.") };
		SignerDouble working = new();
		AuthenticationContextDouble context = new(
			AuthenticationWire.KeyAccepted("ssh-ed25519", broken.PublicKey.Blob),
			AuthenticationWire.KeyAccepted("ssh-ed25519", working.PublicKey.Blob),
			AuthenticationWire.Success());

		await new SshPublicKeyAuthenticationMethod(broken, working).AuthenticateAsync(context, Token);

		Assert.Equal(3, context.Requests.Count);
		Assert.Equal(working.PublicKey.Blob.ToArray(), AuthenticationWire.PublicKey(context.Requests[^1]).Key);
	}

	// Without a disconnect reason the connection stays up, so the next method can be tried.
	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-005")]
	public async Task OnlySigner_Failing_GivesTheMethodUp_WithoutASignedRequest()
	{
		SignerDouble broken = new() { Failure = new InvalidOperationException("The device is gone.") };
		AuthenticationContextDouble context = new(AuthenticationWire.KeyAccepted("ssh-ed25519", broken.PublicKey.Blob));

		SshException? failure = await context.RunAsync(new SshPublicKeyAuthenticationMethod(broken), Token);

		Assert.IsType<SshAuthenticationException>(failure);
		Assert.Null(failure.DisconnectReason);
		Assert.Same(broken.Failure, failure.InnerException);
		Assert.False(AuthenticationWire.PublicKey(Assert.Single(context.Requests)).IsSigned);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-003")]
	public async Task KeyThatSignsOnlyWithSha1_IsNotOffered()
	{
		SignerDouble signer = new("ssh-rsa");
		AuthenticationContextDouble context = new()
		{
			PeerExtensions = new Dictionary<string, ReadOnlyMemory<byte>> { ["server-sig-algs"] = "ssh-rsa"u8.ToArray() },
		};

		await new SshPublicKeyAuthenticationMethod(signer).AuthenticateAsync(context, Token);

		Assert.Empty(context.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-006")]
	public async Task NoFurtherKey_IsTried_OnceTheMethodIsNoLongerListed()
	{
		AuthenticationContextDouble context = new(AuthenticationWire.Failure("password"));

		await new SshPublicKeyAuthenticationMethod(new SignerDouble(), new SignerDouble()).AuthenticateAsync(context, Token);

		Assert.Single(context.Requests);
	}

	// A client that registered ssh-rsa, as the legacy package does, falls back to it (RFC 8332 section 3.3).
	[Theory]
	[InlineData(null, "rsa-sha2-512,ssh-rsa")]
	[InlineData("ssh-rsa", "ssh-rsa")]
	[InlineData("rsa-sha2-256,ssh-rsa", "rsa-sha2-256")]
	[InlineData("ssh-ed25519", "rsa-sha2-512")]
	[Trait("Case", "TC-LEGACY-007")]
	public async Task RegisteredSshRsa_IsTheFallback_ForAServerThatTakesNoSha2Name(string? serverSigAlgs, string asked)
	{
		ArgumentNullException.ThrowIfNull(asked);
		SignerDouble signer = new("ssh-rsa", SHA512, SHA256, "ssh-rsa");
		AuthenticationContextDouble context = new()
		{
			Afterwards = AuthenticationWire.Failure("publickey"),
			PeerExtensions = serverSigAlgs is null
				? new Dictionary<string, ReadOnlyMemory<byte>>()
				: new Dictionary<string, ReadOnlyMemory<byte>> { ["server-sig-algs"] = Encoding.ASCII.GetBytes(serverSigAlgs) },
			PublicKeyAlgorithms = [SHA512, SHA256, "ssh-rsa"],
		};

		await context.RunAsync(new SshPublicKeyAuthenticationMethod(signer), Token);

		Assert.Equal(asked.Split(','), context.Requests.Select(static fields => AuthenticationWire.PublicKey(fields).Algorithm));
	}

	[Fact]
	[Trait("Case", "TC-LEGACY-007")]
	public async Task RegisteredSshRsa_SignsForAKeyThatOffersNothingElse()
	{
		SignerDouble signer = new("ssh-rsa", "ssh-rsa");
		AuthenticationContextDouble context = new(AuthenticationWire.KeyAccepted("ssh-rsa", signer.PublicKey.Blob), AuthenticationWire.Success())
		{
			PublicKeyAlgorithms = ["ssh-rsa"],
		};

		await new SshPublicKeyAuthenticationMethod(signer).AuthenticateAsync(context, Token);

		Assert.Equal("ssh-rsa", Assert.Single(signer.Signed).Algorithm);
	}

	[Fact]
	[Trait("Case", "TC-CNSA-002")]
	public async Task SignatureNameTheClientDoesNotAllow_IsNotOffered()
	{
		SignerDouble refused = new("ssh-rsa", SHA256);
		SignerDouble allowed = new("ssh-rsa", SHA512, SHA256);
		AuthenticationContextDouble context = new(AuthenticationWire.KeyAccepted(SHA512, allowed.PublicKey.Blob), AuthenticationWire.Success())
		{
			Allowed = [SHA512],
		};

		await new SshPublicKeyAuthenticationMethod(refused, allowed).AuthenticateAsync(context, Token);

		Assert.Empty(refused.Signed);
		Assert.Equal(2, context.Requests.Count);
		Assert.Equal(SHA512, Assert.Single(allowed.Signed).Algorithm);
	}

	public void Dispose() => _timeout.Dispose();
}
