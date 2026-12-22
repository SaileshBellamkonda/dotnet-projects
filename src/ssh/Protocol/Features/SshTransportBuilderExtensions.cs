// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
	public static ISshTransportBuilder UpdateLimits(this ISshTransportBuilder scope, string owner, Action<SshLimits> update) => throw new NotImplementedException();

	/// <summary>Selects the connector that opens carriers, for the whole container.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="connector">The connector.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshTransportBuilder UseCarrierConnector(this ISshTransportBuilder scope, string owner, ISshCarrierConnector connector) => throw new NotImplementedException();

	/// <summary>Adds a layer over accepted carriers, on top of the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the layer, such as <c>tls</c>.</param>
	/// <param name="layer">The layer.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder AddCarrierLayer(this ISshTransportBuilder scope, string owner, string name, ISshCarrierLayer layer) => throw new NotImplementedException();

	/// <summary>Removes a carrier layer.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key of the layer.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder RemoveCarrierLayer(this ISshTransportBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Selects a connector that needs services of the host, for the whole container.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder UseCarrierConnector(this ISshTransportBuilder scope, string owner, string name, Func<IServiceProvider, ISshCarrierConnector> factory) => throw new NotImplementedException();

	/// <summary>Adds a carrier layer that needs services of the host, on top of the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the layer.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder AddCarrierLayer(this ISshTransportBuilder scope, string owner, string name, Func<IServiceProvider, ISshCarrierLayer> factory) => throw new NotImplementedException();

	/// <summary>Adds an extension to announce and receive.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="extension">The extension; the key is its name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder AddExtension(this ISshTransportBuilder scope, string owner, ISshExtension extension) => throw new NotImplementedException();

	/// <summary>Adds an extension that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name the extension made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder AddExtension(this ISshTransportBuilder scope, string owner, string name, Func<IServiceProvider, ISshExtension> factory) => throw new NotImplementedException();

	/// <summary>Removes an extension.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the extension.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshTransportBuilder RemoveExtension(this ISshTransportBuilder scope, string owner, string name) => throw new NotImplementedException();
}
