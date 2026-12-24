// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Testing;

/// <summary>The scripted client against a server of the libraries.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class FakeClientTests : IDisposable
{
	private const string OWNER = "test";
	private const string PASSWORD = "correct horse";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public FakeClientTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	[Fact]
	[Trait("Case", "TC-KIT-011")]
	public async Task WrongThenRightPassword_IsRecordedAsFailureThenSuccess()
	{
		await using SshTestNetwork network = new();
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.AddHostKey(OWNER, "test", hostKey);
		builder.UsePasswordVerifier(OWNER, new OnePassword());
		builder.UseListener(OWNER, network);
		// A server refuses every login that no policy allows.
		builder.AddAuthorizationPolicy(OWNER, "login", new AllowLogin());
		await using ServiceProvider server = services.BuildServiceProvider();
		server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in server.GetServices<IHostedService>())
		{
			await service.StartAsync(Token);
		}

		try
		{
			await using SshFakeClient client = await SshFakeClient.ConnectAsync(
				await network.ConnectAsync(new DnsEndPoint("server.example.test", 22), Token),
				Token);

			await client.SendAsync(PasswordRequest("wrong"), Token);
			await client.ReceiveAsync(Token);
			await client.SendAsync(PasswordRequest(PASSWORD), Token);
			await client.ReceiveAsync(Token);

			Assert.Equal(
				[SshMessageNumbers.USERAUTH_FAILURE, SshMessageNumbers.USERAUTH_SUCCESS],
				client.Received.Select(static message => message.Number));
		}
		finally
		{
			foreach (IHostedService service in server.GetServices<IHostedService>())
			{
				await service.StopAsync(new CancellationToken(canceled: true));
			}
		}
	}

	public void Dispose() => _timeout.Dispose();

	private static SshMessage PasswordRequest(string password) => SshAuthenticationMessages.Request(new SshAuthenticationRequest
	{
		UserName = "alice",
		ServiceName = "ssh-connection",
		MethodName = "password",
		MethodFields = new PeerDataWriter().WriteBoolean(false).WriteString(password).ToArray(),
	});

	private sealed class AllowLogin : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Kind == SshAuthorizationKind.Login ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
	}

	private sealed class OnePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}
}
