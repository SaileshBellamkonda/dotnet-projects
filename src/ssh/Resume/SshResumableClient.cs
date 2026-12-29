// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Protocol.Connection;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Resume;

/// <summary>Connects with the client of the same name and starts shells and commands that can be resumed.</summary>
/// <remarks>Specification: RFC 4254 section 6.</remarks>
internal sealed class SshResumableClient(IServiceProvider provider, string? name) : ISshResumableClient
{
	public ValueTask<ISshResumableSession> StartShellAsync(SshConnectionIdentity identity, SshSessionRequest? request = null, CancellationToken cancellationToken = default) =>
		StartAsync(identity, SshSessionRequests.Shell(), request, "The server refused to start the shell.", cancellationToken);

	public ValueTask<ISshResumableSession> StartCommandAsync(SshConnectionIdentity identity, string command, SshSessionRequest? request = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		return StartAsync(identity, SshSessionRequests.Command(command), request, "The server refused to start the command.", cancellationToken);
	}

	private async ValueTask<ISshResumableSession> StartAsync(
		SshConnectionIdentity identity,
		SshRequest start,
		SshSessionRequest? request,
		string refusal,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(identity);
		ISshClient client = name is null ? provider.GetRequiredService<ISshClient>() : provider.GetRequiredKeyedService<ISshClient>(name);
		int replay = provider.GetRequiredService<IOptionsMonitor<SshResumeOptions>>().Get(name ?? Options.DefaultName).ReplayBufferSize;

		// All are made before anything is sent, so that a value that cannot be sent connects to nothing.
		List<SshRequest> preparing = [];

		if (request?.Terminal is SshTerminalRequest terminal)
		{
			preparing.Add(SshSessionRequests.PseudoTerminal(terminal));
		}

		SshRequest[] variables = request is null
			? []
			: [.. request.Environment.Select(static variable => SshSessionRequests.EnvironmentVariable(variable.Key, variable.Value))];

		return await SshResumableSession
			.StartAsync(client, identity, replay, preparing, variables, start, refusal, cancellationToken)
			.ConfigureAwait(false);
	}
}
