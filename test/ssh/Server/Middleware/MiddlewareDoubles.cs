// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Authorization;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

// What the middleware of a test ran, in order. Specification: none (GoldBull design).
internal sealed class Journal
{
	public List<string> Ran { get; } = [];
}

internal class Recording<TContext>(string name, Journal journal) : ISshServerMiddleware<TContext>
	where TContext : SshServerContext
{
	public async ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default)
	{
		journal.Ran.Add(name);
		await next(context, cancellationToken).ConfigureAwait(false);
		journal.Ran.Add("/" + name);
	}
}

internal sealed class CommandAndForwarding(Journal journal)
	: ISshServerMiddleware<SshCommandMiddlewareContext>, ISshServerMiddleware<SshForwardingMiddlewareContext>
{
	public ValueTask InvokeAsync(SshCommandMiddlewareContext context, SshMiddlewareNext<SshCommandMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		journal.Ran.Add("command");

		return next(context, cancellationToken);
	}

	public ValueTask InvokeAsync(SshForwardingMiddlewareContext context, SshMiddlewareNext<SshForwardingMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		journal.Ran.Add("forwarding");

		return next(context, cancellationToken);
	}
}

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class CommandAndShell(Journal journal)
	: ISshServerMiddleware<SshCommandMiddlewareContext>, ISshServerMiddleware<SshShellMiddlewareContext>
{
	public ValueTask InvokeAsync(SshCommandMiddlewareContext context, SshMiddlewareNext<SshCommandMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		journal.Ran.Add("both");

		return next(context, cancellationToken);
	}

	public ValueTask InvokeAsync(SshShellMiddlewareContext context, SshMiddlewareNext<SshShellMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		journal.Ran.Add("both");

		return next(context, cancellationToken);
	}
}

internal sealed class CommandAndRequest
	: ISshServerMiddleware<SshCommandMiddlewareContext>, ISshServerMiddleware<SshRequestMiddlewareContext>
{
	public ValueTask InvokeAsync(SshCommandMiddlewareContext context, SshMiddlewareNext<SshCommandMiddlewareContext> next, CancellationToken cancellationToken = default) =>
		next(context, cancellationToken);

	public ValueTask InvokeAsync(SshRequestMiddlewareContext context, SshMiddlewareNext<SshRequestMiddlewareContext> next, CancellationToken cancellationToken = default) =>
		next(context, cancellationToken);
}

internal sealed class GuardOfClass(Journal journal) : Recording<SshCommandMiddlewareContext>("class", journal);

internal sealed class MarkerOnly : ISshServerMiddleware;

internal sealed class CustomAndBase : ISshServerMiddleware<CustomContext>, ISshServerMiddleware<SshServerContext>
{
	public ValueTask InvokeAsync(CustomContext context, SshMiddlewareNext<CustomContext> next, CancellationToken cancellationToken = default) =>
		next(context, cancellationToken);

	public ValueTask InvokeAsync(SshServerContext context, SshMiddlewareNext<SshServerContext> next, CancellationToken cancellationToken = default) =>
		next(context, cancellationToken);
}

// A context of another assembly than those of the libraries.
internal sealed class CustomContext : SshServerContext;

internal static class Contexts
{
	private static readonly SshAuthenticatedUser _user = new() { UserName = "alice" };

	public static SshConnectionMiddlewareContext Connection() => new() { ServerName = null, Items = new SshMiddlewareItems() };

	public static SshRequestMiddlewareContext Request() =>
		new() { ServerName = null, Items = new SshMiddlewareItems(), Kind = SshAuthorizationKind.GlobalRequest, User = _user };

	public static SshCommandMiddlewareContext Command() =>
		new() { ServerName = null, Items = new SshMiddlewareItems(), Kind = SshAuthorizationKind.ChannelRequest, User = _user, Command = "ls" };

	public static SshShellMiddlewareContext Shell() =>
		new() { ServerName = null, Items = new SshMiddlewareItems(), Kind = SshAuthorizationKind.ChannelRequest, User = _user };

	public static SshForwardingMiddlewareContext Forwarding() => new()
	{
		ServerName = null,
		Items = new SshMiddlewareItems(),
		Kind = SshAuthorizationKind.ChannelOpen,
		User = _user,
		ForwardingKind = SshForwardingKind.Tcp,
		Direction = GoldBull.Ssh.Forwarding.SshForwardingOperation.Connect,
	};

	public static CustomContext Custom() => new() { ServerName = null, Items = new SshMiddlewareItems(), RemoteEndPoint = new IPEndPoint(IPAddress.Loopback, 1) };
}

// One container with servers, and the journal their middleware write to.
internal sealed class Servers : IAsyncDisposable
{
	private readonly ServiceCollection _services = new();
	private ServiceProvider? _provider;

	public Servers() => _services.AddSingleton(Journal);

	public Journal Journal { get; } = new();

	public IServiceCollection Services => _services;

	public ISshServerBuilder Add(string? name = null) => _services.AddSshServer(name);

	public Recording<TContext> Middleware<TContext>(string name)
		where TContext : SshServerContext => new(name, Journal);

	public async Task<IReadOnlyList<string>> RunAsync<TContext>(TContext context, string? server = null, CancellationToken cancellationToken = default)
		where TContext : SshServerContext
	{
		_provider ??= _services.BuildServiceProvider();
		Journal.Ran.Clear();
		_ = await _provider.GetRequiredService<SshServerMiddlewarePipelines>()
			.For<TContext>(server)
			.RunAsync(context, static (_, _) => ValueTask.CompletedTask, cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		return [.. Journal.Ran];
	}

	public async ValueTask DisposeAsync()
	{
		if (_provider is not null)
		{
			await _provider.DisposeAsync().ConfigureAwait(false);
		}
	}
}
