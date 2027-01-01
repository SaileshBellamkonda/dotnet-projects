// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Middleware;

namespace GoldBull.Ssh.Middleware;

/// <summary>
/// Logs every connect and operation of the client.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The middleware pipeline builds it.")]
internal sealed class ClientLog : ISshClientMiddleware<SshClientContext>
{
	/// <inheritdoc/>
	public async ValueTask InvokeAsync(SshClientContext context, SshMiddlewareNext<SshClientContext> next, CancellationToken cancellationToken = default)
	{
		string asked = context switch
		{
			SshConnectMiddlewareContext connect => $"connect to {connect.Identity?.HostName}",
			SshClientCommandMiddlewareContext command => $"command '{command.Command}'",
			SshOperationMiddlewareContext operation => $"{operation.Kind} {operation.ChannelType}",
			_ => context.GetType().Name,
		};
		Console.WriteLine($"  client log: {asked}");
		await next(context, cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>
/// Keeps the client from asking a server to shut down.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The middleware pipeline builds it.")]
internal sealed class ShutdownGuard : ISshClientMiddleware<SshClientCommandMiddlewareContext>
{
	/// <inheritdoc/>
	public async ValueTask InvokeAsync(
		SshClientCommandMiddlewareContext context,
		SshMiddlewareNext<SshClientCommandMiddlewareContext> next,
		CancellationToken cancellationToken = default)
	{
		if (context.Command.StartsWith("shutdown", StringComparison.Ordinal))
		{
			return;
		}

		await next(context, cancellationToken).ConfigureAwait(false);
	}
}
