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
/// <paramref name="Body"/> is borrowed. When a message is passed to a member, its body stays unchanged until the
/// member returns, or, for an asynchronous member, until the returned task completes, and the member copies whatever it
/// keeps longer. A message that a member returns stays valid for as long as that member says, such as until the key
/// exchange run completes. A body can hold a password or other secret, so it is never logged.
/// </para>
/// <para>
/// Equality compares the number and the memory the body refers to, not the bytes in it.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.
/// </para>
/// </remarks>
public readonly record struct SshMessage(byte Number, ReadOnlyMemory<byte> Body);
