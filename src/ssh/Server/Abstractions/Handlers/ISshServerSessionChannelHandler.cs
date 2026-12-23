// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// A handler of a channel type of its own whose channels are sessions, such as one that keeps a session across
/// connections.
/// </summary>
/// <remarks>
/// <para>
/// A server gives it an <see cref="ISshServerSessionOpenRequest"/>. Its channels are session channels to the policies,
/// the audit and the request handlers, and the rules of a session apply to them. The policies are asked to open a
/// session when the channel is accepted, not before the handler runs, so that the handler can refuse what it must
/// refuse without anybody being asked.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 5.1 and 6.
/// </para>
/// </remarks>
public interface ISshServerSessionChannelHandler : ISshChannelHandler;
