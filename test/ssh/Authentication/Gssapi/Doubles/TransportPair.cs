// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>Two transports over one in-memory carrier, each with its own registry.</summary>
internal sealed class TransportPair : IAsyncDisposable
{
	private readonly List<ServiceProvider> _providers = [];
	private readonly List<IAsyncDisposable> _opened = [];
	private readonly SshEcdsaPrivateKey _hostKey;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public TransportPair() => _hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	/// <summary>Gets the host key of a server that has one.</summary>
	public ISshSigner HostKey => _hostKey;

	/// <summary>Makes a registry with what <paramref name="algorithms"/> adds.</summary>
	public ISshRegistry Registry(Action<ISshAlgorithmsBuilder> algorithms)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(algorithms);
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);

		return provider.GetRequiredService<ISshRegistry>();
	}

	/// <summary>Connects a client and a server transport.</summary>
	/// <param name="algorithms">What both sides add.</param>
	/// <param name="cancellationToken">Observed while the transports connect.</param>
	/// <param name="hostKeys">Whether the server has a host key.</param>
	public async Task<(SshTransport Client, SshTransport Server)> ConnectAsync(
		Action<ISshAlgorithmsBuilder> algorithms,
		CancellationToken cancellationToken,
		bool hostKeys = true)
	{
		SshServerTransportOptions server = new() { Registry = Registry(algorithms), HostKeys = hostKeys ? [HostKey] : [] };
		SshClientTransportOptions client = new()
		{
			Registry = Registry(algorithms),
			HostName = "server.example.com",
			HostKeyVerifier = new GssServerHost.TrustingVerifier(),
		};
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(far, server, cancellationToken).AsTask();
		SshTransport connected = await SshTransport.ConnectAsync(near, client, cancellationToken);
		SshTransport accepted = await accepting;
		_opened.Add(connected);
		_opened.Add(accepted);

		return (connected, accepted);
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IAsyncDisposable item in _opened)
		{
			await item.DisposeAsync();
		}

		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync();
		}

		_hostKey.Dispose();
	}
}
