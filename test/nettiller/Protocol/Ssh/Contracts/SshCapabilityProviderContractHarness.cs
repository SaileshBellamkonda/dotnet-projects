// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Runs the capability provider contract against the provider that <c>UseSshProtocol()</c> registers for <see cref="ISshChannelProvider"/>: the provider is resolved from the service collection, and
/// each lease is a connection to the in-process server opened through the factory of the package.
/// </summary>
/// <remarks>The facility is the channel provider of the connection, so it works when it opens a command channel and reads its output.</remarks>
internal sealed class SshCapabilityProviderContractHarness : IDeviceCapabilityProviderContractHarness<ISshChannelProvider>
{
	private static readonly TimeSpan _closeLimit = TimeSpan.FromSeconds(5);

	private readonly ServiceProvider _services;

	/// <summary>Initializes a new instance of the <see cref="SshCapabilityProviderContractHarness"/> class and resolves the registered provider.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The service provider is disposed with the harness.")]
	internal SshCapabilityProviderContractHarness()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		_services = services.BuildServiceProvider();
		Provider = _services.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>().Single();
	}

	/// <inheritdoc/>
	public DeviceCapabilityProviderContractCapabilities Capabilities { get; } = new();

	/// <inheritdoc/>
	public IDeviceCapabilityProvider<ISshChannelProvider> Provider { get; }

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease owns the server and the transport; on a failed open the server is disposed here.")]
	public async ValueTask<IDeviceCapabilityContractLease<ISshChannelProvider>> OpenLeaseAsync(CancellationToken cancellationToken)
	{
		CarrierServer server = await CarrierServer.StartAsync(cancellationToken: cancellationToken);
		try
		{
			IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(server, closeTimeout: _closeLimit), cancellationToken);
			return new Lease(server, transport);
		}
		catch
		{
			await server.DisposeAsync();
			throw;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _services.DisposeAsync();

	private sealed class Lease(CarrierServer server, IDeviceTransport transport) : IDeviceCapabilityContractLease<ISshChannelProvider>
	{
		public DeviceCapabilityContext Context { get; } = new ContractCapabilityContext(transport);

		public bool IsAlive => transport.IsAlive;

		public async ValueTask ProbeAsync(ISshChannelProvider facility, CancellationToken cancellationToken)
		{
			await using ISshChannel channel = await facility.OpenExecAsync("echo capability", cancellationToken: cancellationToken);
			string output = await StreamReading.ReadTextToEndAsync(channel.Stream, TimeSpan.FromSeconds(20), cancellationToken);
			if (!string.Equals(output, "capability\n", StringComparison.Ordinal))
			{
				throw new ContractViolationException($"The command channel of the facility returned '{output}' instead of 'capability'.");
			}
		}

		public async ValueTask EndAsync(CancellationToken cancellationToken) => await transport.DisposeAsync();

		public async ValueTask DisposeAsync()
		{
			await transport.DisposeAsync();
			await server.DisposeAsync();
		}
	}
}
