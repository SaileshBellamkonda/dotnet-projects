// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Creates the real <see cref="IDeviceEndpointResolver"/> of a credential domain for the tests of the layers above the client, so that they judge ports by the rule of the core and not by a copy of it.
/// </summary>
/// <remarks>
/// <para>
/// The resolver comes from a container that registered NetTiller with the options instance it is given and the session protocol the descriptor describes, the way a host registers them. The protocol is a double that opens nothing:
/// the layers above the client ask where a call goes and never open a connection through the resolver.
/// </para>
/// </remarks>
internal static class TestEndpoints
{
	private const string OWNER = "GoldBull.NetTiller.TestKit";

	/// <summary>Creates the endpoint resolver of a credential domain.</summary>
	/// <param name="options">The options of the credential domain; the instance is used as it is, so a later change to it is seen by the resolver.</param>
	/// <param name="transport">The descriptor of the session protocol the credential domain selected, or <see langword="null"/> for a domain that selected none.</param>
	/// <returns>A resolver over <paramref name="options"/> and <paramref name="transport"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	internal static IDeviceEndpointResolver Resolver(NetTillerOptions options, TransportDescriptor? transport)
	{
		ArgumentNullException.ThrowIfNull(options);

		ServiceCollection services = new();
		_ = services.AddSingleton<IOptions<NetTillerOptions>>(Options.Create(options));
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (transport is not null)
		{
			_ = builder.UseCustomProtocol(OWNER, transport, new NoConnectionFactory(transport.Key));
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<IDeviceEndpointResolver>();
	}

	// The factory that stands for the protocol in the registration. The resolver never asks it to open anything.
	private sealed class NoConnectionFactory(string name) : IDeviceTransportFactory
	{
		public string Name { get; } = name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
