// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>One entry of the log of the server.</summary>
/// <param name="Session">The session id.</param>
/// <param name="FromClient">Whether the client sent it.</param>
/// <param name="Text">The message; what the server sent is as written, framing included.</param>
internal sealed record NetConfServerMessage(uint Session, bool FromClient, string Text);
