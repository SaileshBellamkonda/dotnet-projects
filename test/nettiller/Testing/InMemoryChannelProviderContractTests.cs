// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these are its contract scenarios.

namespace GoldBull.NetTiller.Testing;

/// <summary>Runs the channel provider contract scenarios against <see cref="InMemoryChannelProvider"/>.</summary>
public sealed class InMemoryChannelProviderContractTests : DeviceChannelProviderContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter disposes the harness after the scenario.")]
	protected override ValueTask<IDeviceChannelProviderContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IDeviceChannelProviderContractHarness>(new InMemoryChannelHarness());
}

/// <summary>The in-memory provider with a budget of three, without service channels, and a loopback server that does what a request asks.</summary>
internal sealed class InMemoryChannelHarness : IDeviceChannelProviderContractHarness
{
	private readonly InMemoryChannelProvider _provider;

	private readonly List<Task> _servers = [];

	public InMemoryChannelHarness(DeviceChannelCapabilities? capabilities = null) =>
		_provider = new InMemoryChannelProvider(Serve)
		{
			Capabilities = capabilities ?? new() { SupportsCommand = true, SupportsForward = true, MaxConcurrentChannels = 3 },
		};

	public DeviceChannelProviderContractCapabilities Capabilities { get; } = new();

	public IDeviceChannelProvider Provider => _provider;

	public long BytesSent => _provider.BytesSent;

	public DeviceChannelRequest Request(DeviceChannelKind kind, DeviceChannelContractRemote remote) => kind == DeviceChannelKind.Forward
		? DeviceChannelRequest.ForForward(remote.ToString(), 1)
		: new() { Kind = kind, Value = remote.ToString() };

	public ValueTask LoseConnectionAsync(CancellationToken cancellationToken = default)
	{
		_provider.LoseConnection();
		return ValueTask.CompletedTask;
	}

	public async ValueTask DisposeAsync()
	{
		_provider.LoseConnection();
		await Task.WhenAll(_servers);
	}

	private void Serve(DeviceChannelRequest request, InMemoryChannelPair pair)
	{
		switch (Enum.Parse<DeviceChannelContractRemote>(request.Value.Split(':')[0]))
		{
			case DeviceChannelContractRemote.Echo:
				_servers.Add(EchoAsync(pair));
				break;
			case DeviceChannelContractRemote.Greet:
				pair.ServerStream.Write("hello\n"u8);
				End(pair, 0);
				break;
			case DeviceChannelContractRemote.Flood:
				for (int i = 0; i < 64; i++)
				{
					pair.ServerStream.Write(new byte[1024]);
					if (request.MaxBufferedBytes is not null)
					{
						break;
					}
				}

				pair.ServerStream.Write(new byte[1024]);
				break;
			case DeviceChannelContractRemote.Fail:
				End(pair, 7);
				break;
			default:
				break;
		}
	}

	private static void End(InMemoryChannelPair pair, int status)
	{
		if (pair.Channel.Kind == DeviceChannelKind.Command)
		{
			pair.Exit(status);
		}
		else
		{
			pair.CompleteServerWriting();
		}
	}

	private static async Task EchoAsync(InMemoryChannelPair pair)
	{
		try
		{
			await pair.ServerStream.CopyToAsync(pair.ServerStream);
			End(pair, 0);
		}
		catch (DeviceConnectionException)
		{
			// The scenario ended the connection or disposed the channel.
		}
	}
}
