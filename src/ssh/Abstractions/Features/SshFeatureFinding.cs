// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// Something a verb has to say about the set-up.
/// </summary>
/// <param name="Seam">The seam.</param>
/// <param name="Key">The key of the item on the seam.</param>
/// <param name="BuilderName">The name of the client or server; <see langword="null"/> for the unnamed one.</param>
/// <param name="Severity">Whether it stops the host.</param>
/// <param name="Text">What to say. It holds no secret and nothing that came from a peer or a user.</param>
/// <param name="Owner">The package whose verb found it.</param>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public readonly record struct SshFeatureFinding(string Seam, string Key, string? BuilderName, SshFeatureSeverity Severity, string Text, string Owner);
