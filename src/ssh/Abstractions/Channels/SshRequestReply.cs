// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// The answer to a global request.
/// </summary>
/// <param name="Succeeded"><see langword="true"/> for success.</param>
/// <param name="Data">The encoded response fields of a success; empty otherwise.</param>
/// <remarks>
/// <para>
/// A handler hands the data over with the reply and does not change it afterwards. A caller that receives a reply owns
/// its data.
/// </para>
/// <para>
/// Specification: RFC 4254 section 4.
/// </para>
/// </remarks>
public readonly record struct SshRequestReply(bool Succeeded, ReadOnlyMemory<byte> Data);
