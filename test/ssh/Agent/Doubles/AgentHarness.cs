// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>
/// An agent of the library with a controlled clock, reached over in-memory connections. It is also the connector of
/// those connections.
/// </summary>
internal sealed class AgentHarness : ISshAgentConnector, IAsyncDisposable
{
	public const string OWNER = "Contoso.Ssh.Tests";

	private readonly ServiceProvider _provider;
	private readonly CancellationTokenSource _stop = new();
	private readonly ConcurrentQueue<Task> _served = new();

	public AgentHarness(Action<SshAgentOptions>? configure = null, Action<ISshAlgorithmsBuilder>? algorithms = null)
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		if (algorithms is not null)
		{
			builder.ConfigureAlgorithms(algorithms);
		}

		_provider = services.BuildServiceProvider();
		SshAgentOptions options = new() { TimeProvider = Time };
		configure?.Invoke(options);
		Agent = new SshAgent(_provider.GetRequiredService<ISshRegistry>(), options);
	}

	public ManualTimeProvider Time { get; } = new();

	public SshAgent Agent { get; }

	/// <summary>Gets how many connections were made.</summary>
	public int Connections => _served.Count;

	/// <summary>Opens a connection for a test that speaks the messages itself.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The wire owns its end and the agent the other.")]
	public AgentWire OpenWire()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		_served.Enqueue(Agent.ServeAsync(server, _stop.Token));

		return new AgentWire(client);
	}

	public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(OpenWire().Connection);

	public async ValueTask DisposeAsync()
	{
		await Agent.DisposeAsync();
		await _stop.CancelAsync();
		await Task.WhenAll(_served).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_stop.Dispose();
		await _provider.DisposeAsync();
	}
}

/// <summary>Waits for what another task of a test brings about.</summary>
internal static class Waiting
{
	public static async Task UntilAsync(Func<bool> condition, CancellationToken cancellationToken)
	{
		while (!condition())
		{
			await Task.Delay(10, cancellationToken);
		}
	}
}
