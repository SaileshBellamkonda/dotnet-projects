// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using GoldBull.ContainerLab.Testing;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The loopback ports that a test connects to as "closed", for the test projects that may not be granted the internals of ContainerLab.Testing.
/// </summary>
/// <remarks>
/// The helper that does the work, and the reasons it holds the socket instead of releasing it, are documented on <c>ClosedPorts</c> in ContainerLab.Testing; this type only makes it
/// reachable through the public surface of this library, so that a test project whose source guard forbids an internals grant from any package it references (the one of NetTiller.Testing)
/// still gets a port that no other socket of the process can take.
/// </remarks>
public static class LoopbackPorts
{
	/// <summary>Reserves a loopback port that nothing listens on and nothing else can bind, and holds it until the process ends.</summary>
	/// <returns>The port. A connection to it is refused at once.</returns>
	/// <exception cref="SocketException">The operating system could not bind a socket.</exception>
	public static int ReserveClosed() => ClosedPorts.Reserve();
}
