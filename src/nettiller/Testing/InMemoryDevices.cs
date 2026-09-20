// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The devices that a container serves over the fake-device protocol: one <see cref="InMemoryDevice"/> for each host, created the first time a call or a test asks for it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TestProtocolBuilderExtensions.UseFakeDeviceProtocol"/> registers one instance as a singleton of the container. The transport factory of the protocol opens each connection to the device of the host that the call names, so a test that asks
/// this directory for a host before the call (to give the device a fault) and after it (to read what the call did) talks about the same device as the session. A configuration can only be staged by a session, because no member of the device seeds one. A host is compared ignoring case.
/// </para>
/// <para>The directory is thread-safe. It is shared by every credential domain of the container, because the devices belong to the world of the test and not to a protocol selection.</para>
/// </remarks>
public sealed class InMemoryDevices
{
	private readonly ConcurrentDictionary<string, InMemoryDevice> _devices = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the device of a host, creating it when the host has none.</summary>
	/// <param name="host">The host name or address of the device, as a call names it.</param>
	/// <returns>The device of the host: always the same instance for the same host. A device that is created here is named by the host as it was first written, and that name is the one in its prompt.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="host"/> is empty or white space.</exception>
	public InMemoryDevice For(string host)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);

		return _devices.GetOrAdd(host, static name => new InMemoryDevice(name));
	}
}
