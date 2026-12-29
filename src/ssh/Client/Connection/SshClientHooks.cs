// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// The hooks only serve experimental features, and an application has to have added one for any to run.
#pragma warning disable GBSSH007

namespace GoldBull.Ssh.Client.Connection;

// The connection hooks a client has, with the server one connection was asked for.
// Specification: none (GoldBull design).
internal sealed class SshClientHooks(IEnumerable<ISshClientConnectionHook> hooks, string hostName, int port)
{
	private readonly ISshClientConnectionHook[] _hooks = [.. hooks];

	public SshClientHookSessions Attach(SshPublicKey? hostKey, bool trustedByVerifier, SshConnectionOptions options, ILogger? logger)
	{
		if (_hooks.Length == 0)
		{
			return SshClientHookSessions.None;
		}

		SshClientConnectionSetup setup = new()
		{
			HostName = hostName,
			Port = port,
			HostKey = hostKey,
			IsHostKeyTrustedByVerifier = trustedByVerifier,
		};

		return SshClientHookSessions.Attach(
			_hooks.Select<ISshClientConnectionHook, Func<ISshConnectionHookSession?>>(hook => () => hook.Attach(setup)),
			options,
			static handler => handler,
			error => SshClientLog.HookFailed(logger, error));
	}

	public static SshClientHooks Of(IServiceProvider provider, string? name, SshConnectionIdentity identity) => new(
		name is null ? provider.GetServices<ISshClientConnectionHook>() : provider.GetKeyedServices<ISshClientConnectionHook>(name),
		identity.HostName,
		identity.Port);
}
