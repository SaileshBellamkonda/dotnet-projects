// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>A packet that was received and, where keys are in force, authenticated and decrypted.</summary>
/// <remarks>Specification: RFC 4253 sections 6 and 6.4.</remarks>
/// <param name="SequenceNumber">The number of the packet in its direction; it is never sent.</param>
/// <param name="Payload">The payload; it stays valid until the next read.</param>
public readonly record struct SshPacket(uint SequenceNumber, ReadOnlyMemory<byte> Payload);
