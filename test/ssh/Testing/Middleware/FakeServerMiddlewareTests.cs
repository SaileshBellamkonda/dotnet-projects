// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Testing.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Testing.Middleware;

/// <summary>Middleware in the fake server, registered through what its start configures.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FakeServerMiddlewareTests : IDisposable
{
	private const string COMMAND = "uptime";
	private const string ANSWER = "up 1 day\n";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public FakeServerMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWKIT-001")]
	public async Task CommandMiddleware_RunsOnce_AndTheCommandIsAnswered()
	{
		ConcurrentQueue<string> ran = new();
		await using SshFakeServer server = await StartAsync(builder => builder.AddMiddleware(KitClient.OWNER, "command", new Command(ran)), Token);
		await using KitClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);

		(string output, uint? status) = await client.RunAsync(connection, COMMAND, Token);

		Assert.Equal((ANSWER, 0u), (output, status));
		Assert.Equal(["command"], ran);
		Assert.Equal(new SshFakeCommand { UserName = KitClient.USER, Command = COMMAND, Expected = true }, Assert.Single(server.Commands));
	}

	[Fact]
	[Trait("Case", "TC-MWKIT-002")]
	public async Task RefusingMiddleware_FailsTheRequest_AndNoCommandIsListed()
	{
		await using SshFakeServer server = await StartAsync(Refuse, Token);
		await using KitClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);

		Exception? refused = await Record.ExceptionAsync(() => client.StartAsync(connection, COMMAND, Token));

		Assert.IsType<SshException>(refused, exactMatch: false);
		Assert.Empty(server.Commands);
	}

	[Fact]
	[Trait("Case", "TC-MWKIT-003")]
	public async Task NoCallback_LogsInAndRunsTheCommand()
	{
		await using SshFakeServer server = await StartAsync(configure: null, Token);
		await using KitClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);

		(string output, uint? status) = await client.RunAsync(connection, COMMAND, Token);

		Assert.Equal((ANSWER, 0u), (output, status));
		Assert.True(Assert.Single(server.Authentications, static attempt => attempt.Method == "password").Accepted);
	}

	[Fact]
	[Trait("Case", "TC-MWKIT-004")]
	public async Task TwoServers_OnlyTheOneWithTheMiddlewareRefuses()
	{
		await using SshFakeServer refusing = await StartAsync(Refuse, Token);
		await using SshFakeServer plain = await StartAsync(configure: null, Token);
		await using KitClient first = new(refusing.Connector);
		await using KitClient second = new(plain.Connector);
		await using ISshConnection toRefusing = await first.ConnectAsync(refusing.HostKey, Token);
		await using ISshConnection toPlain = await second.ConnectAsync(plain.HostKey, Token);

		Exception? refused = await Record.ExceptionAsync(() => first.StartAsync(toRefusing, COMMAND, Token));
		(string output, _) = await second.RunAsync(toPlain, COMMAND, Token);

		Assert.IsType<SshException>(refused, exactMatch: false);
		Assert.Equal(ANSWER, output);
	}

	[Fact]
	[Trait("Case", "TC-MWKIT-005")]
	public async Task ServerAndClientMiddleware_EachRunOncePerEvent()
	{
		ConcurrentQueue<string> ran = new();
		await using SshFakeServer server = await StartAsync(builder =>
		{
			builder.Services.AddSingleton(ran);
			// Declared against the order of the events, which the builder cannot change.
			builder.UseMiddleware(static pipeline => pipeline
				.For<SshCommandMiddlewareContext>(static commands => commands.Use<Command>())
				.For<SshLoginMiddlewareContext>(static logins => logins.Use<Login>())
				.For<SshConnectionMiddlewareContext>(static connections => connections.Use<Connection>()));
		}, Token);
		await using KitClient client = new(server.Connector, builder =>
		{
			builder.Services.AddSingleton(ran);
			builder.UseMiddleware(static pipeline => pipeline
				.For<SshConnectMiddlewareContext>(static connects => connects.Use<Connect>())
				.For<SshOperationMiddlewareContext>(static operations => operations.Use<Operation>()));
		});
		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);

		(string output, _) = await client.RunAsync(connection, COMMAND, Token);

		Assert.Equal(ANSWER, output);
		Assert.Equal(["connection", "login", "command"], ran.Where(static name => !name.StartsWith("client ", StringComparison.Ordinal)));
		Assert.Equal(
			["client connect", "client ChannelOpen", "client Command"],
			ran.Where(static name => name.StartsWith("client ", StringComparison.Ordinal)));
	}

	private static void Refuse(ISshServerBuilder builder) => builder.AddMiddleware(KitClient.OWNER, "refuse", new Refusal());

	private static async Task<SshFakeServer> StartAsync(Action<ISshServerBuilder>? configure, CancellationToken cancellationToken = default)
	{
		SshFakeServer server = await SshFakeServer.StartAsync(configure: configure, cancellationToken: cancellationToken);

		return server.AcceptPassword(KitClient.USER, KitClient.PASSWORD).AnswerCommand(COMMAND, ANSWER);
	}

	private sealed class Refusal : ISshServerMiddleware<SshCommandMiddlewareContext>
	{
		public ValueTask InvokeAsync(SshCommandMiddlewareContext context, SshMiddlewareNext<SshCommandMiddlewareContext> next, CancellationToken cancellationToken = default) =>
			ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
	private sealed class Connection(ConcurrentQueue<string> ran) : ISshServerMiddleware<SshConnectionMiddlewareContext>
	{
		public ValueTask InvokeAsync(SshConnectionMiddlewareContext context, SshMiddlewareNext<SshConnectionMiddlewareContext> next, CancellationToken cancellationToken = default)
		{
			ran.Enqueue("connection");

			return next(context, cancellationToken);
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
	private sealed class Login(ConcurrentQueue<string> ran) : ISshServerMiddleware<SshLoginMiddlewareContext>
	{
		public ValueTask InvokeAsync(SshLoginMiddlewareContext context, SshMiddlewareNext<SshLoginMiddlewareContext> next, CancellationToken cancellationToken = default)
		{
			ran.Enqueue("login");

			return next(context, cancellationToken);
		}
	}

	private sealed class Command(ConcurrentQueue<string> ran) : ISshServerMiddleware<SshCommandMiddlewareContext>
	{
		public ValueTask InvokeAsync(SshCommandMiddlewareContext context, SshMiddlewareNext<SshCommandMiddlewareContext> next, CancellationToken cancellationToken = default)
		{
			ran.Enqueue("command");

			return next(context, cancellationToken);
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
	private sealed class Connect(ConcurrentQueue<string> ran) : ISshClientMiddleware<SshConnectMiddlewareContext>
	{
		public ValueTask InvokeAsync(SshConnectMiddlewareContext context, SshMiddlewareNext<SshConnectMiddlewareContext> next, CancellationToken cancellationToken = default)
		{
			ran.Enqueue("client connect");

			return next(context, cancellationToken);
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
	private sealed class Operation(ConcurrentQueue<string> ran) : ISshClientMiddleware<SshOperationMiddlewareContext>
	{
		public ValueTask InvokeAsync(SshOperationMiddlewareContext context, SshMiddlewareNext<SshOperationMiddlewareContext> next, CancellationToken cancellationToken = default)
		{
			ran.Enqueue("client " + context.Kind);

			return next(context, cancellationToken);
		}
	}
}
