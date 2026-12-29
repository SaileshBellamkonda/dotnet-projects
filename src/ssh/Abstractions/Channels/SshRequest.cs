// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// A global request or a channel request.
/// </summary>
/// <param name="Name">The request name, a registered one or <c>name@domain</c>.</param>
/// <param name="Data">The encoded fields that follow the reply flag; empty when the request has none.</param>
/// <param name="WantReply"><see langword="true"/> when the sender waits for success or failure.</param>
/// <remarks>
/// <para>
/// A request given to a handler has <paramref name="Data"/> that stays valid until the handler's task completes. The
/// data of a request being sent is read before the send completes. It can hold secrets and is never logged. A name
/// from a peer that breaks the naming rules never reaches a handler.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 4 and 5.4.
/// </para>
/// </remarks>
public readonly record struct SshRequest(string Name, ReadOnlyMemory<byte> Data, bool WantReply);
