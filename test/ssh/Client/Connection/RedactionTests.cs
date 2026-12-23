// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.Protocol.Authentication;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>No secret of a client reaches its logs, spans, metrics or the errors of the library.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RedactionTests : IDisposable
{
	private const string PASSPHRASE = "canary-passphrase-1201";
	private const string WRONG_PASSPHRASE = "canary-passphrase-9954";
	private const string WRONG_PASSWORD = "canary-password-2417";
	private const string ANSWER = "canary-answer-7730";
	private const string COMMAND = "canary-command-0386";
	private const string INPUT = "canary-input-6195";
	private const string OUTPUT = "canary-output-4472";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RedactionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-CLIENT-036")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key owns the key it is given.")]
	public async Task Session_WithSecretsOfEveryKind_ReportsNone()
	{
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] scalar = ecdsa.ExportParameters(includePrivateParameters: true).D!;
		using SshEcdsaPrivateKey key = new(ecdsa);
		string[] pem = [.. SshPrivateKeyFile.Write(key, new SshPrivateKeyWriteOptions { Unencrypted = true })
			.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
			.Where(static line => !line.StartsWith('-'))];
		string encrypted = SshPrivateKeyFile.Write(key, new SshPrivateKeyWriteOptions { Passphrase = PASSPHRASE.AsMemory(), Iterations = 10_000 });
		ServiceCollection services = new();
		services.AddSsh();
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();
		SshKeyException unread = Assert.Throws<SshKeyException>(() => SshPrivateKeyFile.Parse(encrypted, registry, WRONG_PASSPHRASE));
		using ISshPrivateKey loaded = SshPrivateKeyFile.Parse(encrypted, registry, PASSPHRASE);
		ProgramDouble program = new() { BeforeAnswer = static (channel, _, token) => WriteAsync(channel.Stream, OUTPUT, token) };
		await using ServingServer server = new(program.Configure);
		server.Answer = static request => request?.MethodName switch
		{
			"keyboard-interactive" => [SshAuthenticationMessages.InformationRequest(new SshPromptRound { Prompts = [new SshPrompt("Code: ", Echo: false)] })],
			"password" => TestServer.AnswerPassword(request),
			_ => [SshAuthenticationMessages.Failure(["publickey", "keyboard-interactive", "password"], partialSuccess: false)],
		};
		await using TestClient client = PoolClient.Create(server, log: log);
		SshConnectionIdentity refused = Identity(
			new SshPublicKeyAuthenticationMethod(loaded),
			new SshKeyboardInteractiveAuthenticationMethod(new PromptHandlerDouble(ANSWER)),
			new SshPasswordAuthenticationMethod(new PasswordProviderDouble(WRONG_PASSWORD)));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(refused, Token));

		// A callback of the application may say the secret in its own error, which the client passes on and reports by type.
		SshConnectionIdentity failing = Identity(new SshKeyboardInteractiveAuthenticationMethod(new PromptHandlerDouble(ANSWER)
		{
			BeforeAnswer = static _ => throw new InvalidOperationException($"No answer like {ANSWER}."),
		}));
		await Assert.ThrowsAnyAsync<Exception>(() => client.ConnectAsync(failing, Token));

		await using (ISshConnection connection = await client.ConnectAsync(Identity(new SshPasswordAuthenticationMethod(new PasswordProviderDouble(TestServer.PASSWORD))), Token))
		{
			ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
			await using ISshRemoteProgram running = await new SshSessionClient().StartCommandAsync(channel, COMMAND, cancellationToken: Token);
			await WriteAsync(running.Channel.Stream, INPUT, Token);
			await SessionFixture.ReadTextAsync(running.Channel.Stream, OUTPUT, Token);
		}

		string[] secrets =
		[
			PASSPHRASE, WRONG_PASSPHRASE, WRONG_PASSWORD, TestServer.PASSWORD, ANSWER, COMMAND, INPUT, OUTPUT,
			Convert.ToHexString(scalar), Convert.ToBase64String(scalar), .. pem,
		];
		string[] reported =
		[
			.. log.Entries.Select(static entry => entry.Message),
			.. telemetry.Activities,
			.. telemetry.Measurements,
			failure.ToString(),
			unread.ToString(),
		];
		Assert.NotEmpty(pem);
		Assert.NotEmpty(log.Entries);
		Assert.NotEmpty(telemetry.Activities);
		Assert.NotEmpty(telemetry.Measurements);
		Assert.Contains("keyboard-interactive", server.Server.AuthenticationRequests);
		Assert.Contains("publickey", server.Server.AuthenticationRequests);
		Assert.All(secrets, secret => Assert.DoesNotContain(reported, text => text.Contains(secret, StringComparison.OrdinalIgnoreCase)));
	}

	private static SshConnectionIdentity Identity(params ISshClientAuthenticationMethod[] methods) =>
		PoolClient.Identity() with { Credentials = new SshCredentialSet { Methods = methods } };

	private static async Task WriteAsync(Stream stream, string text, CancellationToken cancellationToken)
	{
		await stream.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
		await stream.FlushAsync(cancellationToken);
	}
}
