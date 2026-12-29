// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>A request as it was read from a client.</summary>
/// <remarks>Specification: RFC 4819 section 4.</remarks>
/// <param name="Name">The name the request starts with; empty when not even that could be read.</param>
/// <param name="Version">The version both sides use.</param>
/// <param name="Request">The request, or <see langword="null"/> when the packet is not the request its name says.</param>
internal sealed record SshPublicKeyCall(string Name, int Version, SshPublicKeyRequest? Request);

/// <summary>What a request is answered with.</summary>
/// <remarks>Specification: RFC 4819 sections 3.3 and 4.</remarks>
/// <param name="Status">The status that ends the answer.</param>
/// <param name="Entries">The packets sent before the status of a request that succeeded.</param>
internal sealed record SshPublicKeyAnswer(SshPublicKeyStatus Status, IReadOnlyList<ArrayBufferWriter<byte>> Entries);
