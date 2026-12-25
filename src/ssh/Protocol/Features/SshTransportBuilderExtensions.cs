// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of limits, extensions and carriers.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8308 section 2.
/// </para>
/// </remarks>
public static class SshTransportBuilderExtensions
{
	/// <summary>Changes the limits of the connections.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that changes them.</param>
	/// <param name="update">The change. Several changes apply in the order of the calls.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshTransportBuilder UpdateLimits(this ISshTransportBuilder scope, string owner, Action<SshLimits> update)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentNullException.ThrowIfNull(update);

		if (SshFeatureOperations.Update(scope, owner, SshFeatureSeams.LIMITS, SshServiceCollectionExtensions.LIMITS_KEY, SshFeatureScope.Builder))
		{
			_ = scope.Services.Configure(scope.Name ?? Options.DefaultName, update);
		}

		return scope;
	}

	/// <summary>Selects the connector that opens carriers, for the whole container.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="connector">The connector.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshTransportBuilder UseCarrierConnector(this ISshTransportBuilder scope, string owner, ISshCarrierConnector connector)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Use(scope, owner, SshFeatureSeams.CARRIER_CONNECTOR, connector, SshFeatureScope.Container);

		return scope;
	}

	/// <summary>Adds a layer over accepted carriers, on top of the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the layer, such as <c>tls</c>.</param>
	/// <param name="layer">The layer.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder AddCarrierLayer(this ISshTransportBuilder scope, string owner, string name, ISshCarrierLayer layer)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		SshVerbs.Add(scope, owner, SshFeatureSeams.CARRIER_LAYER, name, layer);

		return scope;
	}

	/// <summary>Removes a carrier layer.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key of the layer.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder RemoveCarrierLayer(this ISshTransportBuilder scope, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.CARRIER_LAYER, name);

		return scope;
	}

	/// <summary>Selects a connector that needs services of the host, for the whole container.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder UseCarrierConnector(this ISshTransportBuilder scope, string owner, string name, Func<IServiceProvider, ISshCarrierConnector> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.UseFactory(scope, owner, SshFeatureSeams.CARRIER_CONNECTOR, name, factory, SshFeatureScope.Container);

		return scope;
	}

	/// <summary>Adds a carrier layer that needs services of the host, on top of the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the layer.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder AddCarrierLayer(this ISshTransportBuilder scope, string owner, string name, Func<IServiceProvider, ISshCarrierLayer> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.CARRIER_LAYER, name, factory, null);

		return scope;
	}

	/// <summary>Adds an extension to announce and receive.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="extension">The extension; the key is its name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	/// <remarks>
	/// <para>
	/// The extension belongs to the side of the builder: a client and a server of one name each take only their own.
	/// Added for both sides, it serves both.
	/// </para>
	/// </remarks>
	public static ISshTransportBuilder AddExtension(this ISshTransportBuilder scope, string owner, ISshExtension extension)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(extension);
		SshVerbs.Add(scope, owner, SshFeatureSeams.EXTENSION, extension.Name, extension, extension.Name);

		return scope;
	}

	/// <summary>Adds an extension that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name the extension made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	/// <remarks>
	/// <para>
	/// The extension belongs to the side of the builder, like one given as an instance.
	/// </para>
	/// </remarks>
	public static ISshTransportBuilder AddExtension(this ISshTransportBuilder scope, string owner, string name, Func<IServiceProvider, ISshExtension> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.EXTENSION, name, factory, static item => item.Name, name);

		return scope;
	}

	/// <summary>Removes an extension.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the extension.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder RemoveExtension(this ISshTransportBuilder scope, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.EXTENSION, name);

		return scope;
	}
}
