// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Compliance;
using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Hosting;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(TelemetryGroup.NAME)]
public sealed class RedactionTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RedactionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SRVTEL-003")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public async Task Session_WithSecrets_NoneReachesLogsOrTelemetry()
	{
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
		byte[] scalar = key.ExportParameters(includePrivateParameters: true).D!;
		using SshEcdsaPrivateKey added = new(key);
		string[] pem = [.. SshPrivateKeyFile.Write(added, new SshPrivateKeyWriteOptions { Unencrypted = true })
			.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
			.Where(static line => !line.StartsWith('-'))];

		// The host key is read from an encrypted file, once with a wrong passphrase first.
		string encrypted = SshPrivateKeyFile.Write(added, new SshPrivateKeyWriteOptions { Passphrase = "canary-passphrase".AsMemory(), Iterations = 10_000 });
		await using ServiceProvider services = Registry();
		ISshRegistry registry = services.GetRequiredService<ISshRegistry>();
		SshKeyException refused = Assert.Throws<SshKeyException>(() => SshPrivateKeyFile.Parse(encrypted, registry, "canary-wrong-passphrase"));
		using ISshPrivateKey loaded = SshPrivateKeyFile.Parse(encrypted, registry, "canary-passphrase");
		PromptingAuthenticator prompting = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, log: log, configure: builder =>
		{
			builder.AddHostKey(ServerHost.OWNER, "added", loaded);
			builder.UseInteractiveAuthenticator(ServerHost.OWNER, prompting);
			builder.UpdateServerOptions(ServerHost.OWNER, options => options.InteractiveFailureDelay = TimeSpan.Zero);
		});
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		Assert.False(await client.TryPasswordAsync(ClientPeer.USER, "canary-wrong-password", Token));
		await AnswerPromptAsync(client, "canary-prompt-answer");
		Assert.True(await client.TryPasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token));
		client.StartConnection();
		Assert.Equal("canary-channel-data", await client.RunAsync("canary-channel-data", Token));
		await client.Connection.DisconnectAsync(cancellationToken: Token);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);

		string[] secrets =
		[
			"canary-wrong-password",
			ServerHost.PASSWORD,
			"canary-prompt-answer",
			"canary-channel-data",
			Convert.ToHexString(scalar),
			Convert.ToBase64String(scalar),
			"canary-passphrase",
			"canary-wrong-passphrase",
			.. pem,
		];
		string[] everything = [.. log.Entries.Select(entry => entry.Everything), .. telemetry.Activities, .. telemetry.Measurements, refused.ToString()];
		Assert.NotEmpty(pem);
		Assert.Equal("canary-prompt-answer", prompting.Answer);
		Assert.NotEmpty(log.Entries);
		Assert.NotEmpty(telemetry.Activities);
		Assert.NotEmpty(telemetry.Measurements);
		Assert.All(secrets, secret => Assert.DoesNotContain(everything, text => text.Contains(secret, StringComparison.OrdinalIgnoreCase)));
	}

	// An authenticator of the application may well say the answer in its error; the server reports the type alone.
	[Fact]
	[Trait("Case", "TC-SRVTEL-003")]
	public async Task AuthenticatorThatFailsWithTheAnswer_PutsItInNoLogOrSpan()
	{
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		PromptingAuthenticator prompting = new() { FailWithTheAnswer = true };
		await using ServerHost host = await ServerHost.StartAsync(Token, log: log, configure: builder =>
		{
			builder.UseInteractiveAuthenticator(ServerHost.OWNER, prompting);
			builder.UpdateServerOptions(ServerHost.OWNER, options => options.InteractiveFailureDelay = TimeSpan.Zero);
		});
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		await AnswerPromptAsync(client, "canary-prompt-answer");
		await client.DisposeAsync();
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);

		Assert.Equal("canary-prompt-answer", prompting.Answer);
		string[] everything = [.. log.Entries.Select(entry => entry.Everything), .. telemetry.Activities, .. telemetry.Measurements];
		Assert.NotEmpty(log.Entries);
		Assert.NotEmpty(telemetry.Activities);
		Assert.DoesNotContain(everything, static text => text.Contains("canary", StringComparison.Ordinal));
	}

	// A user name can single a person out, and now and then it is a password typed in the wrong field.
	[Fact]
	[Trait("Case", "TC-SRVTEL-003")]
	public async Task AuthenticatedUserName_IsMaskedInTheLog()
	{
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, log: log);

		await LogInAndLeaveAsync(host, "canary-user-4410");

		string[] everything = [.. log.Entries.Select(entry => entry.Everything), .. telemetry.Activities, .. telemetry.Measurements];
		Assert.Contains(everything, static text => text.Contains(": ************4410 authenticated with password", StringComparison.Ordinal));
		Assert.DoesNotContain(everything, static text => text.Contains("canary", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-003")]
	public async Task AuthenticatedUserName_IsWhatARegisteredRedactorMakesOfIt()
	{
		using RecordingLoggerFactory log = new();
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			log: log,
			configure: static builder => builder.Services.AddSingleton<IRedactorProvider>(NullRedactorProvider.Instance));

		await LogInAndLeaveAsync(host, "named-user");

		Assert.Contains(log.Entries, static entry => entry.Message.Contains(": named-user authenticated with password", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-005")]
	public async Task Logs_ControlCharactersFromThePeer_AreEscaped()
	{
		using RecordingLoggerFactory log = new();
		// The name is let through, so that what the log does with the rest of it is seen.
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			log: log,
			configure: static builder => builder.Services.AddSingleton<IRedactorProvider>(NullRedactorProvider.Instance));
		const string HOSTILE = "\u001b[31m\r\nforged-entry";
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token, user: "peer-marker" + HOSTILE);

		await client.RunAsync("command" + HOSTILE, Token);
		await client.Connection.DisconnectAsync(SshDisconnectReason.ByApplication, "goodbye" + HOSTILE, Token);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);

		Assert.Contains(log.Entries, entry => entry.Message.Contains("peer-marker", StringComparison.Ordinal));
		Assert.All(log.Entries, entry => Assert.DoesNotContain(entry.Message, char.IsControl));
	}

	private static ServiceProvider Registry()
	{
		ServiceCollection services = new();
		services.AddSsh();

		return services.BuildServiceProvider();
	}

	private async Task LogInAndLeaveAsync(ServerHost host, string user)
	{
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token, user: user);
		await client.Connection.DisconnectAsync(cancellationToken: Token);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);
	}

	// One keyboard-interactive exchange of RFC 4256: the request, the server's prompt, the answer and its refusal.
	private async Task AnswerPromptAsync(ClientPeer client, string answer)
	{
		byte[] fields = new PeerDataWriter().WriteString(string.Empty).WriteString(string.Empty).ToArray();
		SshMessage prompt = await client.AuthenticateAsync(ClientPeer.USER, "keyboard-interactive", fields, Token);
		Assert.Single(SshAuthenticationMessages.ParseInformationRequest(prompt).Prompts);

		await client.Transport.SendAsync(SshAuthenticationMessages.InformationResponse([answer.ToCharArray()]), Token);
		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, (await client.ReceiveAsync(Token)).Number);
	}

	private sealed class PromptingAuthenticator : ISshInteractiveAuthenticator
	{
		public string? Answer { get; private set; }

		public bool FailWithTheAnswer { get; init; }

		public async ValueTask<bool> AuthenticateAsync(ISshInteractiveConversation conversation, CancellationToken cancellationToken = default)
		{
			SshPromptRound round = new() { Prompts = [new SshPrompt("Code: ", Echo: false)] };
			IReadOnlyList<char[]> answers = await conversation.AskAsync(round, cancellationToken).ConfigureAwait(false);
			Answer = new string(answers[0]);

			return FailWithTheAnswer ? throw new InvalidOperationException($"No account takes {Answer}.") : false;
		}
	}
}
