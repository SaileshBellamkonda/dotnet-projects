// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Resume.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Resume;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ResumeTests : ResumeTestBase
{
	[Fact]
	[Trait("Case", "TC-RESUME-001")]
	public async Task WithoutTheSetting_NeitherSideAdvertises()
	{
		ResumeServer server = await StartServerAsync(new ServerSettings { Resume = false });
		ISshClient client = BuildClient(resume: false).GetRequiredService<ISshClient>();
		await using ISshConnection connection = await client.ConnectAsync(Identity(), Token);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await channel.SendRequestAsync(SshSessionRequests.Shell(), Token);
		ResumeProgram program = await server.NextProgramAsync(Token);

		Assert.DoesNotContain(SshResumeNames.EXTENSION, connection.PeerExtensions.Keys);
		Assert.DoesNotContain(SshResumeNames.EXTENSION, program.Channel.Connection.PeerExtensions.Keys);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-002")]
	public async Task ServerOnly_BehavesAsWithoutResume()
	{
		ResumeServer server = await StartServerAsync();
		ISshClient client = BuildClient(resume: false).GetRequiredService<ISshClient>();
		await using ISshConnection connection = await client.ConnectAsync(Identity(), Token);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await channel.SendRequestAsync(SshSessionRequests.Shell(), Token);
		ResumeProgram program = await server.NextProgramAsync(Token);

		Network.Cut();

		await program.Disposed.WaitAsync(Token);
		Assert.Equal("session", program.Channel.ChannelType);
		await server.UntilHeldAsync(0, Token);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-002")]
	public async Task ClientOnly_BehavesAsWithoutResume()
	{
		ResumeServer server = await StartServerAsync(new ServerSettings { Resume = false });
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		await LoseAsync(session);

		SshResumeException failure = await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));

		Assert.Equal(SshResumeFailure.NotAvailable, failure.Failure);
		Assert.Equal("session", program.Channel.ChannelType);
		Assert.Single(server.Programs);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-003")]
	public async Task NamesOfTheFeature_HaveThePrivateForm()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);

		Assert.Contains(SshResumeNames.EXTENSION, session.Connection.PeerExtensions.Keys);
		Assert.Contains(SshResumeNames.EXTENSION, program.Channel.Connection.PeerExtensions.Keys);
		Assert.True(session.CanResume);
		Assert.Matches(@"^[^@,\s]+@[^@,\s]+$", SshResumeNames.EXTENSION);

		// The type on the wire is the private one; every rule of the server sees a session.
		Assert.Equal("session", program.Channel.ChannelType);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-004")]
	public async Task NetworkLoss_AttachesTheSameProgramAndEveryLineArrivesOnce()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		await program.WriteAsync(Lines(1, 50), Token);
		await ExpectAsync(session.Stream, Lines(1, 50));

		await LoseAsync(session);
		await server.UntilHeldAsync(1, Token);
		Time.Advance(TimeSpan.FromSeconds(10));
		await program.WriteAsync(Lines(51, 150), Token);
		await session.ResumeAsync(Token);
		await program.WriteAsync(Lines(151, 200), Token);

		await ExpectAsync(session.Stream, Lines(51, 200));
		Assert.Equal(2, server.Authentications);
		Assert.Single(server.Programs);
		Assert.False(program.Disposed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-005")]
	public async Task AttachBeforeAuthentication_EndsTheConnectionAndLeavesTheSession()
	{
		ResumeServer server = await StartServerAsync();
		byte[] secret = await HoldAsync(server);
		ServiceProvider raw = BuildClient(resume: false);
		ISshCarrier carrier = await Network.ConnectAsync(new IPEndPoint(IPAddress.Loopback, 22), Token);
		await using SshTransport transport = await SshTransport.ConnectAsync(
			carrier,
			new SshClientTransportOptions
			{
				Registry = raw.GetRequiredService<ISshRegistry>(),
				HostName = "server.example",
				HostKeyVerifier = new TrustingVerifier(),
			},
			Token);
		await transport.RequestServiceAsync("ssh-userauth", Token);
		byte[] open = new PeerDataWriter()
			.WriteString(SshResumeNames.EXTENSION)
			.WriteUInt32(0)
			.WriteUInt32(65536)
			.WriteUInt32(32768)
			.ToArray();
		open = [.. open, .. AttachData([secret], RandomNumberGenerator.GetBytes(32))];

		await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_OPEN, open), Token);

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await transport.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
		await server.UntilHeldAsync(1, Token);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-006")]
	public async Task Secrets_AreLongDifferentAndNeverInTheClear()
	{
		ResumeServer server = await StartServerAsync(new ServerSettings
		{
			Options = static options => (options.MaximumSessionsPerUser, options.MaximumSessions) = (1001, 1001),
		});
		ISshConnection connection = await ConnectRawAsync();
		List<byte[]> secrets = [];

		for (int index = 0; index < 1000; index++)
		{
			(ISshChannel channel, byte[] secret) = await StartRawAsync(connection);
			secrets.Add(secret);
			await channel.DisposeAsync();
		}

		IReadOnlyList<byte[]> seen = Network.Seen;
		Assert.All(secrets, static secret => Assert.True(secret.Length >= 32));
		Assert.Equal(secrets.Count, secrets.Select(Convert.ToHexString).Distinct(StringComparer.Ordinal).Count());
		Assert.Contains(seen, static bytes => bytes.AsSpan().IndexOf("SSH-2.0-"u8) >= 0);
		Assert.All(secrets, secret => Assert.DoesNotContain(seen, bytes => bytes.AsSpan().IndexOf(secret) >= 0));
		Assert.NotEmpty(server.Programs);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-007")]
	public async Task StolenSecretWithoutCredentials_AttachesNothing()
	{
		ResumeServer server = await StartServerAsync();
		byte[] secret = await HoldAsync(server);

		await Assert.ThrowsAsync<SshAuthenticationException>(() => ConnectRawAsync("alice", "guessed"));

		await server.UntilHeldAsync(1, Token);
		await AttachRawAsync(await ConnectRawAsync(), secret);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-008")]
	public async Task SecretOfAnotherUser_IsRefusedAsAnUnknownOne()
	{
		ResumeServer server = await StartServerAsync();
		byte[] secret = await HoldAsync(server);
		ISshConnection bob = await ConnectRawAsync("bob");

		SshChannelOpenException stolen = await RefusedAsync(bob, secret);
		SshChannelOpenException unknown = await RefusedAsync(bob, RandomNumberGenerator.GetBytes(32));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, stolen.FailureReason);
		Assert.Equal((unknown.FailureReason, unknown.Description), (stolen.FailureReason, stolen.Description));
		await server.UntilHeldAsync(1, Token);
		await AttachRawAsync(await ConnectRawAsync(), secret);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-009")]
	public async Task ReplayedSecret_IsRefusedAndTheNewOneWorks()
	{
		ResumeServer server = await StartServerAsync();
		byte[] first = await HoldAsync(server);
		ISshConnection resumed = await ConnectRawAsync();
		(ISshChannel _, byte[] second) = await AttachRawAsync(resumed, first);
		Network.Cut();
		await server.UntilHeldAsync(1, Token);
		ISshConnection again = await ConnectRawAsync();

		await RefusedAsync(again, first);
		await AttachRawAsync(again, second);

		Assert.NotEqual(first, second);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-010")]
	public async Task SecretUsedTwiceAtOnce_AttachesExactlyOnce()
	{
		ResumeServer server = await StartServerAsync();
		byte[] secret = await HoldAsync(server);
		ISshConnection first = await ConnectRawAsync();
		ISshConnection second = await ConnectRawAsync();

		SshChannelOpenException?[] outcomes = await Task.WhenAll(TryAttachAsync(first, secret), TryAttachAsync(second, secret));

		// One of two is refused, and like any used secret; the other attached.
		SshChannelOpenException loser = Assert.Single(outcomes.OfType<SshChannelOpenException>());
		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, loser.FailureReason);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-011")]
	public async Task EveryRefusal_LooksTheSameAndCountsAsAFailedAttempt()
	{
		ResumeServer server = await StartServerAsync(new ServerSettings
		{
			Server = static builder => builder.UpdateDefenceOptions(ResumeServer.OWNER, static options => options.LockoutFailures = 4),
		});
		byte[] expired = await HoldAsync(server);
		Time.Advance(TimeSpan.FromMinutes(6));
		await server.UntilHeldAsync(0, Token);
		byte[] used = await HoldAsync(server);
		await AttachRawAsync(await ConnectRawAsync(), used);
		byte[] others = await HoldAsync(server);
		ISshConnection bob = await ConnectRawAsync("bob");

		List<(SshChannelOpenFailureReason Reason, string Description)> refusals = [];

		foreach (byte[] secret in new[] { RandomNumberGenerator.GetBytes(32), used, expired, others })
		{
			SshChannelOpenException refused = await RefusedAsync(bob, secret);
			refusals.Add((refused.FailureReason, refused.Description));
		}

		Assert.Single(refusals.Distinct());
		SshDisconnectedException locked = await Assert.ThrowsAsync<SshDisconnectedException>(() => ConnectRawAsync("bob"));
		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, locked.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-012")]
	public async Task TenWrongSecrets_LockTheAddressOut()
	{
		await StartServerAsync();
		ISshConnection bob = await ConnectRawAsync("bob");

		for (int index = 0; index < 10; index++)
		{
			await RefusedAsync(bob, RandomNumberGenerator.GetBytes(32));
		}

		SshDisconnectedException locked = await Assert.ThrowsAsync<SshDisconnectedException>(() => ConnectRawAsync("bob"));
		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, locked.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-013")]
	public async Task AnotherTrustedHostKey_FailsTheResumeBeforeTheSecretIsSent()
	{
		ResumeServer first = await StartServerAsync();
		ResumeServer impostor = await StartServerAsync(otherHostKey: true);
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await first.NextProgramAsync(Token);
		await LoseAsync(session);
		Network.Server = impostor;

		SshResumeException failure = await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));

		Assert.Equal(SshResumeFailure.HostKeyChanged, failure.Failure);
		Assert.Empty(impostor.Programs);
		Assert.Equal(0, impostor.Authentications);
		Network.Server = first;
		await session.ResumeAsync(Token);
		await program.WriteAsync("back\n", Token);
		await ExpectAsync(session.Stream, "back\n");
	}

	private async Task<ISshResumableSession> ShellAsync()
	{
		ISshResumableClient client = BuildClient().GetRequiredService<ISshResumableClient>();

		return await client.StartShellAsync(Identity(), cancellationToken: Token);
	}

	private async Task LoseAsync(ISshResumableSession session)
	{
		ISshConnection connection = session.Connection;
		Network.Cut();
		await connection.Closed.WaitAsync(Token);
	}

	/// <summary>Starts a session by hand, loses it and gives its secret.</summary>
	private async Task<byte[]> HoldAsync(ResumeServer server, ISshConnection? on = null)
	{
		ISshConnection connection = on ?? await ConnectRawAsync();
		(ISshChannel _, byte[] secret) = await StartRawAsync(connection);
		int held = server.Connections.List().Count(static entry => entry.Held);
		Network.CutLast();
		await server.UntilHeldAsync(held + 1, Token);

		return secret;
	}

	/// <summary>Attaches, and gives the refusal or <see langword="null"/> when attached.</summary>
	private async Task<SshChannelOpenException?> TryAttachAsync(ISshConnection connection, byte[] secret)
	{
		try
		{
			await AttachRawAsync(connection, secret);

			return null;
		}
		catch (SshChannelOpenException refused)
		{
			return refused;
		}
	}

	private static string Lines(int first, int last) =>
		string.Concat(Enumerable.Range(first, last - first + 1).Select(static number => string.Create(CultureInfo.InvariantCulture, $"line {number}\n")));

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
