// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// One protocol message as it travels in a packet payload, without packet framing, padding, compression or encryption.
/// </summary>
/// <param name="Number">The message number; <see cref="SshMessageNumbers"/> names the shared ones.</param>
/// <param name="Body">The encoded fields that follow the message number.</param>
/// <remarks>
/// <para>
/// <paramref name="Body"/> is borrowed. Code that is given a message may read it until the member that received it
/// returns, or, for an asynchronous member, until the returned task completes, and copies whatever it keeps longer.
/// Code that creates a message keeps the buffer unchanged for that same period. A body can hold a password or other
/// secret, so it is never logged.
/// </para>
/// <para>
/// Equality compares the number and the memory the body refers to, not the bytes in it.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.
/// </para>
/// </remarks>
public readonly record struct SshMessage(byte Number, ReadOnlyMemory<byte> Body);
