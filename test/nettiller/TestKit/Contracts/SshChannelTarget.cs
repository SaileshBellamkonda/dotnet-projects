// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// A host and port on the device's side of the network, as a direct-tcpip channel addresses it.
/// </summary>
/// <param name="Host">The host name or address, as the device resolves it.</param>
/// <param name="Port">The TCP port.</param>
public sealed record SshChannelTarget(string Host, int Port);
