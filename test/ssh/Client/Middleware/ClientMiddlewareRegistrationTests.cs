// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>Proves registration of the middleware of a client.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClientMiddlewareRegistrationTests
{
	private const string OWNER = "contoso";

	/// <summary>Verifies that each client gets its own middleware.</summary>
	[Fact, Trait("Case", "TC-MWREG-016")]
	public async Task RunAsync_WithNamedClients_ShouldRunOnlyTheirOwn()
	{
		// Arrange
		Journal journal = new();
		ServiceCollection services = new();
		_ = services.AddSshClient("first").AddMiddleware(OWNER, "one", new Recording<SshClientContext>("one", journal));
		_ = services.AddSshClient("second").AddMiddleware(OWNER, "two", new Recording<SshClientContext>("two", journal));
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshClientMiddlewarePipelines pipelines = provider.GetRequiredService<SshClientMiddlewarePipelines>();

		// Act
		IReadOnlyList<string> first = pipelines.For<SshClientContext>("first").Names;
		IReadOnlyList<string> second = pipelines.For<SshClientContext>("second").Names;

		// Assert
		Assert.Equal([OWNER + "/one"], first);
		Assert.Equal([OWNER + "/two"], second);
	}

	/// <summary>Verifies that adding twice adds once and that a removed middleware does not run.</summary>
	[Fact, Trait("Case", "TC-MWREG-017")]
	public async Task RunAsync_AfterAddingTwiceAndRemoving_ShouldRunTheFirstOnce()
	{
		// Arrange
		Journal journal = new();
		ServiceCollection services = new();
		Recording<SshClientContext> first = new("a", journal);
		_ = services.AddSshClient()
			.AddMiddleware(OWNER, "a", first)
			.AddMiddleware(OWNER, "a", first)
			.AddMiddleware(OWNER, "b", new Recording<SshClientContext>("b", journal))
			.RemoveMiddleware(OWNER, "b");

		// Act
		IReadOnlyList<string> ran = await ClientRun.RunAsync(services, journal, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["a"], ran);
	}

	/// <summary>Verifies that an instance and a factory registration both start and run.</summary>
	[Fact, Trait("Case", "TC-MWREG-018")]
	public async Task RunAsync_WithAnInstanceAndAFactory_ShouldRunBoth()
	{
		// Arrange
		Journal journal = new();
		ServiceCollection services = new();
		_ = services.AddSshClient()
			.AddMiddleware(OWNER, "instance", new Recording<SshClientContext>("instance", journal))
			.AddMiddleware(OWNER, "factory", _ => new Recording<SshClientCommandMiddlewareContext>("factory", journal));

		// Act
		IReadOnlyList<string> ran = await ClientRun.RunAsync(services, journal, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["instance", "factory"], ran);
	}

	/// <summary>Verifies that a factory that fails stops the start.</summary>
	[Fact, Trait("Case", "TC-MWREG-019")]
	public async Task StartAsync_WithAFactoryThatFails_ShouldNameTheRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSshClient().AddMiddleware(OWNER, "broken", static _ => throw new NotSupportedException());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Contains(OWNER + "/broken", failure.Message, StringComparison.Ordinal);
	}
}

// Specification: none (GoldBull design).
internal sealed class Journal
{
	public List<string> Ran { get; } = [];
}

internal class Recording<TContext>(string name, Journal journal) : ISshClientMiddleware<TContext>
	where TContext : SshClientContext
{
	public async ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default)
	{
		journal.Ran.Add(name);
		await next(context, cancellationToken).ConfigureAwait(false);
	}
}

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class GuardOfClass(Journal journal) : Recording<SshClientCommandMiddlewareContext>("class", journal);

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A context type of a test; no run of it is needed.")]
internal sealed class OwnContext : SshClientContext;

internal sealed class MarkerOnly : ISshClientMiddleware;

// One container with a client, and the journal its middleware write to.
internal static class ClientRun
{
	public static SshClientCommandMiddlewareContext Command() =>
		new() { ClientName = null, Items = new SshMiddlewareItems(), Kind = SshClientOperationKind.Command, Command = "ls" };

	public static async Task<IReadOnlyList<string>> RunAsync(IServiceCollection services, Journal journal, CancellationToken cancellationToken = default)
	{
		await using ServiceProvider provider = services.BuildServiceProvider();
		provider.GetRequiredService<IStartupValidator>().Validate();
		journal.Ran.Clear();
		_ = await provider.GetRequiredService<SshClientMiddlewarePipelines>()
			.For<SshClientCommandMiddlewareContext>()
			.RunAsync(Command(), static (_, _) => ValueTask.CompletedTask, cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		return [.. journal.Ran];
	}
}
