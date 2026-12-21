// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// One message of a method's own, and how often a peer may send it.
/// </summary>
/// <param name="Number">The message number, from the range of the method's kind.</param>
/// <param name="SentByServer">
/// <see langword="true"/> when the server sends it; <see langword="false"/> when the client does.
/// </param>
/// <param name="MaximumCount">The most times that side sends it in one run of the method.</param>
/// <remarks>
/// <para>
/// A message both sides send has two declarations. The declarations let the libraries end a connection that sends
/// anything else, which strict key exchange depends on.
/// </para>
/// <para>
/// Specification: RFC 4251 section 7.
/// </para>
/// </remarks>
public readonly record struct SshMessageDeclaration(byte Number, bool SentByServer, int MaximumCount);
