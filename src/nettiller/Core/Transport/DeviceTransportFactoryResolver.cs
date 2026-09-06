// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Finds the <see cref="IDeviceTransportFactory"/> of a transport name among the registered factories and explains, with a fixed message, how to select the session protocol when
/// there is none.
/// </summary>
/// <remarks>
/// <para>
/// The wire protocols are packages of their own (see <see cref="IDeviceTransportFactory"/>), so a host that forgot to select one finds out when the first device that
/// needs it is opened. The diagnostic must then tell the developer what to do, without echoing a name or anything else that came from outside, and without knowing which protocol is meant: the message is one constant
/// that points at the <c>Use...Protocol</c> verbs of the NetTiller builder.
/// </para>
/// <para>
/// A credential domain has one session protocol, so the factories it has are normally one: a host replaces a first-party transport (a test double, a hardened build) by selecting its own under the
/// same name with <c>UseCustomProtocol</c>, which removes the factory the domain had. When several factories carry the same name nevertheless (one that was registered directly in the service collection), the last one registered wins.
/// </para>
/// </remarks>
internal static class DeviceTransportFactoryResolver
{
	/// <summary>The message for a missing transport, whatever its name.</summary>
	internal const string MISSING = "No transport is registered for the requested session protocol in this credential domain. Select its session protocol with the matching Use...Protocol verb on the NetTiller builder.";

	/// <summary>Finds the factory registered for a transport name.</summary>
	/// <param name="factories">The registered factories, in registration order.</param>
	/// <param name="name">The transport name, compared ignoring case.</param>
	/// <returns>The last registered factory whose <see cref="IDeviceTransportFactory.Name"/> equals <paramref name="name"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="factories"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty or whitespace.</exception>
	/// <exception cref="DeviceUnsupportedException">No factory is registered for <paramref name="name"/>; the message is fixed (<see cref="MISSING"/>).</exception>
	internal static IDeviceTransportFactory Resolve(IEnumerable<IDeviceTransportFactory> factories, string name)
	{
		ArgumentNullException.ThrowIfNull(factories);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		IDeviceTransportFactory? found = null;
		foreach (IDeviceTransportFactory factory in factories)
		{
			if (string.Equals(factory.Name, name, StringComparison.OrdinalIgnoreCase))
			{
				found = factory;
			}
		}

		return found ?? throw new DeviceUnsupportedException(MISSING);
	}
}
