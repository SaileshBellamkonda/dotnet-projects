// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Features;

/// <summary>The key one authentication method of one client is registered under.</summary>
internal sealed record SshClientMethodKey(string? Client, string Method);

/// <summary>The clients of one service collection and the order of their authentication methods.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshClientSetup
{
	private readonly HashSet<string> _clients = new(StringComparer.Ordinal);
	private readonly List<(SshClientMethodKey Key, ServiceDescriptor Service)> _methods = [];
	private bool _unnamed;

	public static SshClientSetup For(IServiceCollection services)
	{
		if (services.FirstOrDefault(static service => !service.IsKeyedService && service.ServiceType == typeof(SshClientSetup))
			?.ImplementationInstance is SshClientSetup setup)
		{
			return setup;
		}

		setup = new SshClientSetup();
		services.AddSingleton(setup);

		return setup;
	}

	/// <summary>Notes a client and says whether it is new.</summary>
	public bool TryAddClient(string? name)
	{
		if (name is not null)
		{
			return _clients.Add(name);
		}

		bool added = !_unnamed;
		_unnamed = true;

		return added;
	}

	public void AddMethod(IServiceCollection services, SshClientMethodKey key, ServiceDescriptor service)
	{
		services.Add(service);
		_methods.Add((key, service));
	}

	public void RemoveMethod(IServiceCollection services, SshClientMethodKey key)
	{
		foreach ((SshClientMethodKey Key, ServiceDescriptor Service) method in _methods.Where(method => method.Key == key).ToArray())
		{
			services.Remove(method.Service);
			_methods.Remove(method);
		}
	}

	public IReadOnlyList<ISshClientAuthenticationMethod> Methods(IServiceProvider provider, string? client) =>
	[
		.. _methods
			.Where(method => method.Key.Client == client)
			.Select(method => provider.GetRequiredKeyedService<ISshClientAuthenticationMethod>(method.Key)),
	];
}
