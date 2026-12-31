// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A scripted Linux device whose SSH server injects a <see cref="ScriptedFault"/>, a client with a capturing logger pointed at it, and the logger: the arrangement of the
/// device text leak tests.
/// </summary>
internal sealed class LeakRig : IAsyncDisposable
{
	private LeakRig(ScriptedSshServer server, ScriptedClient host, CapturingLoggerProvider logs)
	{
		Server = server;
		Host = host;
		Logs = logs;
	}

	/// <summary>Gets the SSH server that injects the fault.</summary>
	public ScriptedSshServer Server { get; }

	/// <summary>Gets the client host.</summary>
	public ScriptedClient Host { get; }

	/// <summary>Gets everything the client logged.</summary>
	public CapturingLoggerProvider Logs { get; }

	/// <summary>Gets the client under test.</summary>
	public INetTillerClient Client => Host.Client;

	/// <summary>Gets the target that addresses the server.</summary>
	public DeviceTarget Target => Host.Target;

	/// <summary>Starts a server that injects a fault and a client for it.</summary>
	/// <param name="fault">The fault; <see langword="null"/> for a server that fails nothing (the server of a bastion test that is not the bastion).</param>
	/// <param name="createDevice">Creates the device of each shell; <see langword="null"/> for the Linux device of the scenario catalogue.</param>
	/// <param name="configure">Further client option changes; it also receives the server (a bastion test needs its port).</param>
	/// <param name="configureSsh">Further changes to the options of the SSH transport (the jump host, further pins); it also receives the server.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the rig; dispose it when the test ends.</returns>
	public static async Task<LeakRig> StartAsync(ScriptedFault? fault, Func<ScriptedDevice>? createDevice = null, Action<NetTillerOptions, ScriptedSshServer>? configure = null, Action<SshOptions, ScriptedSshServer>? configureSsh = null, CancellationToken cancellationToken = default)
	{
		ScriptedServerOptions options = new() { Fault = fault };
		ScriptedSshServer server = createDevice is null ? await DeviceScenarios.For("linux").StartServerAsync(options, cancellationToken: cancellationToken) : await ScriptedSshServer.StartAsync(createDevice, options, cancellationToken: cancellationToken);
		CapturingLoggerProvider logs = new();
		try
		{
			ScriptedClient host = ScriptedClient.Create(
				server,
				"linux",
				options => configure?.Invoke(options, server),
				services => services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs)),
				ssh => configureSsh?.Invoke(ssh, server));
			return new LeakRig(server, host, logs);
		}
		catch
		{
			await server.DisposeAsync();
			throw;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Host.Dispose();
		await Server.DisposeAsync();
		Logs.Dispose();
	}
}
