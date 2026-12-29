// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// The hooks only serve experimental features, and an application has to have added one for any to run.
#pragma warning disable GBSSH007

namespace GoldBull.Ssh.Server.Hosting;

// The connection hooks a server has.
// Specification: none (GoldBull design).
internal sealed class SshServerHooks(IEnumerable<ISshServerConnectionHook> hooks)
{
	private readonly ISshServerConnectionHook[] _hooks = [.. hooks];

	public static SshServerHooks Of(IServiceProvider provider, string? name) =>
		new(name is null ? provider.GetServices<ISshServerConnectionHook>() : provider.GetKeyedServices<ISshServerConnectionHook>(name));

	public SshServerHookSessions Attach(
		IReadOnlyList<SshPublicKey> hostKeys,
		ISshHostKeyProver prover,
		SshConnectionOptions options,
		Func<ISshGlobalRequestHandler, ISshGlobalRequestHandler> wrap,
		ILogger? logger)
	{
		if (_hooks.Length == 0)
		{
			return SshServerHookSessions.None;
		}

		SshServerConnectionSetup setup = new() { HostKeys = hostKeys, Prover = prover };

		return SshServerHookSessions.Attach(
			_hooks.Select<ISshServerConnectionHook, Func<ISshConnectionHookSession?>>(hook => () => hook.Attach(setup)),
			options,
			wrap,
			error => SshServerLog.HookFailed(logger, error));
	}
}
