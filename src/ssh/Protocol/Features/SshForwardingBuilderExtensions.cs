// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of forwarding.
/// </summary>
/// <remarks>
/// <para>
/// A protocol, its connector and its listener factory share the protocol name. Each has verbs of its own, so that one
/// of them can be replaced alone.
/// </para>
/// <para>
/// What a verb of a client's builder adds serves that client only, and likewise for a server; see
/// <see cref="ISshFeatureBuilder.Role"/>.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.
/// </para>
/// </remarks>
public static class SshForwardingBuilderExtensions
{
	/// <summary>Adds a forwarding protocol by the connector that reaches its targets.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="connector">The connector; the key is its protocol name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshForwardingBuilder AddForwardingConnector(this ISshForwardingBuilder scope, string owner, ISshForwardingConnector connector)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(connector);
		SshVerbs.Add(scope, owner, SshFeatureSeams.FORWARDING_CONNECTOR, connector.ProtocolName, connector);

		return scope;
	}

	/// <summary>Removes a forwarding protocol.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="protocolName">The name of the protocol.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder RemoveForwardingConnector(this ISshForwardingBuilder scope, string owner, string protocolName)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.FORWARDING_CONNECTOR, protocolName);

		return scope;
	}

	/// <summary>Adds a forwarding protocol: the names and encodings of its channels and requests.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="protocol">The protocol; the key is its name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder AddForwardingProtocol(this ISshForwardingBuilder scope, string owner, ISshForwardingProtocol protocol)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(protocol);
		SshVerbs.Add(scope, owner, SshFeatureSeams.FORWARDING_PROTOCOL, protocol.Name, protocol);

		return scope;
	}

	/// <summary>Adds a forwarding protocol that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="protocolName">The name the protocol made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder AddForwardingProtocol(this ISshForwardingBuilder scope, string owner, string protocolName, Func<IServiceProvider, ISshForwardingProtocol> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.FORWARDING_PROTOCOL, protocolName, factory, static item => item.Name);

		return scope;
	}

	/// <summary>Removes a forwarding protocol, with the connector and the listener factory of its name.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="protocolName">The name of the protocol.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder RemoveForwardingProtocol(this ISshForwardingBuilder scope, string owner, string protocolName)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.FORWARDING_PROTOCOL, protocolName);

		// What serves only this protocol goes with it.
		foreach (string part in (string[])[SshFeatureSeams.FORWARDING_CONNECTOR, SshFeatureSeams.FORWARDING_LISTENER])
		{
			if (SshFeatureSetup.Find(scope.Services)?.Log.Has(part, protocolName, scope.Name, SshFeatureRoles.Of(scope, part)) == true)
			{
				SshVerbs.Remove(scope, owner, part, protocolName);
			}
		}

		return scope;
	}

	/// <summary>Adds a connector that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="protocolName">The protocol the connector made must serve.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder AddForwardingConnector(this ISshForwardingBuilder scope, string owner, string protocolName, Func<IServiceProvider, ISshForwardingConnector> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.FORWARDING_CONNECTOR, protocolName, factory, static item => item.ProtocolName);

		return scope;
	}

	/// <summary>Adds what listens for a forwarding protocol.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="listenerFactory">The factory; the key is its protocol name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder AddForwardingListenerFactory(this ISshForwardingBuilder scope, string owner, ISshForwardingListenerFactory listenerFactory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(listenerFactory);
		SshVerbs.Add(scope, owner, SshFeatureSeams.FORWARDING_LISTENER, listenerFactory.ProtocolName, listenerFactory);

		return scope;
	}

	/// <summary>Adds a listener factory that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="protocolName">The protocol the factory made must serve.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder AddForwardingListenerFactory(this ISshForwardingBuilder scope, string owner, string protocolName, Func<IServiceProvider, ISshForwardingListenerFactory> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.FORWARDING_LISTENER, protocolName, factory, static item => item.ProtocolName);

		return scope;
	}

	/// <summary>Removes what listens for a forwarding protocol.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="protocolName">The name of the protocol.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder RemoveForwardingListenerFactory(this ISshForwardingBuilder scope, string owner, string protocolName)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.FORWARDING_LISTENER, protocolName);

		return scope;
	}

	/// <summary>Adds a policy beside the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the policy.</param>
	/// <param name="policy">The policy.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	/// <remarks>
	/// <para>
	/// Every policy is asked. One that denies refuses; without a denial, one that allows permits; when none has
	/// anything to say, or there is no policy, the operation is refused.
	/// </para>
	/// </remarks>
	public static ISshForwardingBuilder AddForwardingPolicy(this ISshForwardingBuilder scope, string owner, string name, ISshForwardingPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		SshVerbs.Add(scope, owner, SshFeatureSeams.FORWARDING_POLICY, name, policy);

		return scope;
	}

	/// <summary>Adds a forwarding policy that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the policy.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder AddForwardingPolicy(this ISshForwardingBuilder scope, string owner, string name, Func<IServiceProvider, ISshForwardingPolicy> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.FORWARDING_POLICY, name, factory, null);

		return scope;
	}

	/// <summary>Removes a forwarding policy.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key of the policy.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder RemoveForwardingPolicy(this ISshForwardingBuilder scope, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.FORWARDING_POLICY, name);

		return scope;
	}

	/// <summary>Selects what resolves the host names of forwarding requests on a server, in place of the system.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="resolver">The resolver.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshForwardingBuilder UseForwardingNameResolver(this ISshForwardingBuilder scope, string owner, ISshNameResolver resolver)
	{
		SshVerbs.Use(scope, owner, SshFeatureSeams.FORWARDING_NAME_RESOLVER, resolver);

		return scope;
	}

	/// <summary>Selects a name resolver that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshForwardingBuilder UseForwardingNameResolver(this ISshForwardingBuilder scope, string owner, string name, Func<IServiceProvider, ISshNameResolver> factory)
	{
		SshVerbs.UseFactory(scope, owner, SshFeatureSeams.FORWARDING_NAME_RESOLVER, name, factory);

		return scope;
	}
}
