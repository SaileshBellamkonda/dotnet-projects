// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>A public key login over a real key exchange, and the connection protocol of both sides on top.</summary>
/// <remarks>Specification: RFC 4253 section 7.2; RFC 4252 sections 5.1 and 7; RFC 4254 sections 5 and 5.1.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LoginOverKeyExchangeTests : IDisposable
{
	private const string USER = "alice";

	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public LoginOverKeyExchangeTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_key.Dispose();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-001")]
	public async Task SignatureOverTheSessionIdentifier_LogsIn_AndTheConnectionCarriesData()
	{
		MemoryKeyStore store = new MemoryKeyStore().With(USER, _key);
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(
			registry => new() { Methods = [new SshServerPublicKeyMethod(registry, new SshAuthorizedKeyVerifier(store, TimeProvider.System))] },
			Token);

		// The peer signs RFC 4252 section 7 data with the identifier its own side of the exchange arrived at.
		SshMessage answer = await session.Client.PublicKeyAsync(USER, _key, Token);
		SshAuthenticatedUser user = await session.Login;

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, answer.Number);
		Assert.False(session.Server.SessionId.IsEmpty);
		Assert.Equal(session.Server.SessionId.ToArray(), session.Client.Transport.SessionId.ToArray());

		await using SshConnection server = SshConnection.Start(session.Server, new() { ChannelHandlers = [new EchoHandler()], UserName = user.UserName });
		await using SshConnection client = SshConnection.Start(session.Client.Transport, new() { UserName = USER });
		await using ISshChannel channel = await client.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);

		// More than a window, so that the adjustments of both sides are part of the run.
		byte[] sent = RandomNumberGenerator.GetBytes(3 * 1024 * 1024);
		byte[] received = new byte[sent.Length];
		Task writing = channel.Stream.WriteAsync(sent, Token).AsTask();
		await channel.Stream.ReadExactlyAsync(received, Token);
		await writing;

		Assert.Equal(sent, received);
	}

	private sealed class EchoHandler : ISshChannelHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken);
			await channel.Stream.CopyToAsync(channel.Stream, cancellationToken);
		}
	}
}
