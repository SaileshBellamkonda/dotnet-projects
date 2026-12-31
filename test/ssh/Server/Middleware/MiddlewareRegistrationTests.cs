// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Protocol.Middleware;
using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>Proves registration and order of the middleware of a server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MiddlewareRegistrationTests
{
	private const string OWNER = "contoso";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Verifies that the order of registration is the order of the run.</summary>
	[Fact, Trait("Case", "TC-MWREG-001")]
	public async Task RunAsync_WithMiddleware_ShouldRunThemInTheOrderAdded()
	{
		// Arrange
		await using Servers servers = new();
		ISshServerBuilder builder = servers.Add();

		foreach (string name in (string[])["a", "b", "c"])
		{
			_ = builder.AddMiddleware(OWNER, name, servers.Middleware<SshServerContext>(name));
		}

		// Act
		IReadOnlyList<string> ran = await servers.RunAsync(Contexts.Request(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["a", "b", "c", "/c", "/b", "/a"], ran);
	}

	/// <summary>Verifies that a middleware over another context is not called.</summary>
	[Fact, Trait("Case", "TC-MWREG-002")]
	public async Task RunAsync_WithoutMatchingMiddleware_ShouldRunNone()
	{
		// Arrange
		await using Servers servers = new();
		_ = servers.Add().AddMiddleware(OWNER, "a", servers.Middleware<SshCommandMiddlewareContext>("a"));

		// Act
		IReadOnlyList<string> ran = await servers.RunAsync(Contexts.Shell(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(ran);
	}

	/// <summary>Verifies that a middleware runs for the context types it implements only.</summary>
	[Fact, Trait("Case", "TC-MWREG-003")]
	public async Task RunAsync_WithAClassOfTwoContexts_ShouldCallItForThoseOnly()
	{
		// Arrange
		await using Servers servers = new();
		_ = servers.Add().AddMiddleware(OWNER, "both", new CommandAndForwarding(servers.Journal));

		// Act
		IReadOnlyList<string> command = await servers.RunAsync(Contexts.Command(), cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<string> forwarding = await servers.RunAsync(Contexts.Forwarding(), cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<string> shell = await servers.RunAsync(Contexts.Shell(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["command"], command);
		Assert.Equal(["forwarding"], forwarding);
		Assert.Empty(shell);
	}

	/// <summary>Verifies that a middleware over a base context sees the derived ones.</summary>
	[Fact, Trait("Case", "TC-MWREG-004")]
	public async Task RunAsync_WithMiddlewareOverBaseContexts_ShouldCoverTheDerivedOnes()
	{
		// Arrange
		await using Servers servers = new();
		_ = servers.Add()
			.AddMiddleware(OWNER, "server", servers.Middleware<SshServerContext>("server"))
			.AddMiddleware(OWNER, "request", servers.Middleware<SshRequestMiddlewareContext>("request"));

		// Act
		IReadOnlyList<string> connection = await servers.RunAsync(Contexts.Connection(), cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<string> command = await servers.RunAsync(Contexts.Command(), cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<string> custom = await servers.RunAsync(Contexts.Request(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["server", "/server"], connection);
		Assert.Equal(["server", "request", "/request", "/server"], command);
		Assert.Equal(["server", "request", "/request", "/server"], custom);
	}

	/// <summary>Verifies that a context declared outside the libraries works.</summary>
	[Fact, Trait("Case", "TC-MWREG-005")]
	public async Task RunAsync_WithAContextOfAnotherAssembly_ShouldRunItsAndItsBase()
	{
		// Arrange
		await using Servers servers = new();
		_ = servers.Add()
			.AddMiddleware(OWNER, "custom", servers.Middleware<CustomContext>("custom"))
			.AddMiddleware(OWNER, "server", servers.Middleware<SshServerContext>("server"));

		// Act
		IReadOnlyList<string> ran = await servers.RunAsync(Contexts.Custom(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["custom", "server", "/server", "/custom"], ran);
	}

	/// <summary>Verifies that each server and client gets its own middleware.</summary>
	[Fact, Trait("Case", "TC-MWREG-016")]
	public async Task RunAsync_WithNamedServersAndAClient_ShouldRunOnlyTheirOwn()
	{
		// Arrange
		await using Servers servers = new();
		_ = servers.Add("first").AddMiddleware(OWNER, "one", servers.Middleware<SshServerContext>("one"));
		_ = servers.Add("second").AddMiddleware(OWNER, "two", servers.Middleware<SshServerContext>("two"));
		_ = servers.Services.AddSshClient("first").AddMiddleware(OWNER, "three", new ClientRecording("three", servers.Journal));

		// Act
		IReadOnlyList<string> first = await servers.RunAsync(Contexts.Connection(), "first", TestContext.Current.CancellationToken);
		IReadOnlyList<string> second = await servers.RunAsync(Contexts.Connection(), "second", TestContext.Current.CancellationToken);
		await using ServiceProvider provider = servers.Services.BuildServiceProvider();
		SshMiddlewarePipeline<SshClientContext> client = provider.GetRequiredService<SshClientMiddlewarePipelines>().For<SshClientContext>("first");

		// Assert
		Assert.Equal(["one", "/one"], first);
		Assert.Equal(["two", "/two"], second);
		Assert.Equal([OWNER + "/three"], client.Names);
	}

	/// <summary>Verifies that adding twice adds once and that a removed middleware does not run.</summary>
	[Fact, Trait("Case", "TC-MWREG-017")]
	public async Task RunAsync_AfterAddingTwiceAndRemoving_ShouldRunTheFirstOnce()
	{
		// Arrange
		await using Servers servers = new();
		Recording<SshServerContext> first = servers.Middleware<SshServerContext>("a");
		_ = servers.Add()
			.AddMiddleware(OWNER, "a", first)
			.AddMiddleware(OWNER, "a", first)
			.AddMiddleware(OWNER, "b", servers.Middleware<SshServerContext>("b"))
			.RemoveMiddleware(OWNER, "b");

		// Act
		IReadOnlyList<string> ran = await servers.RunAsync(Contexts.Connection(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["a", "/a"], ran);
	}

	/// <summary>Verifies that an instance and a factory registration both start and run.</summary>
	[Fact, Trait("Case", "TC-MWREG-018")]
	public async Task RunAsync_WithAnInstanceAndAFactory_ShouldRunBoth()
	{
		// Arrange
		await using ServerHost host = new(server => server
			.AddMiddleware(OWNER, "instance", new Recording<SshServerContext>("instance", new Journal()))
			.AddMiddleware(OWNER, "factory", static _ => new Recording<SshServerContext>("factory", new Journal())));
		await host.StartServicesAsync(Token);
		await using Servers servers = new();
		_ = servers.Add()
			.AddMiddleware(OWNER, "instance", servers.Middleware<SshServerContext>("instance"))
			.AddMiddleware(OWNER, "factory", _ => servers.Middleware<SshServerContext>("factory"));

		// Act
		IReadOnlyList<string> ran = await servers.RunAsync(Contexts.Connection(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["instance", "factory", "/factory", "/instance"], ran);
	}

	/// <summary>Verifies that a factory that fails stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-019")]
	public async Task StartAsync_WithAFactoryThatFails_ShouldNameTheRegistration()
	{
		// Arrange
		await using ServerHost host = new(static server => server.AddMiddleware(OWNER, "broken", static _ => throw new NotSupportedException()));

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		// Assert
		Assert.Contains(OWNER + "/broken", failure.Message, StringComparison.Ordinal);
	}
}

// Specification: none (GoldBull design).
internal sealed class ClientRecording(string name, Journal journal) : ISshClientMiddleware<SshClientContext>
{
	public ValueTask InvokeAsync(SshClientContext context, SshMiddlewareNext<SshClientContext> next, CancellationToken cancellationToken = default)
	{
		journal.Ran.Add(name);

		return next(context, cancellationToken);
	}
}
