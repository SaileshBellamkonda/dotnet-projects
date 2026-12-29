// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// One entry of the feature log.
/// </summary>
/// <param name="Seam">The seam, such as one of <see cref="SshFeatureSeams"/>.</param>
/// <param name="Key">The key of the item on the seam, such as an algorithm name.</param>
/// <param name="Action">What was done.</param>
/// <param name="Scope">What the feature belongs to.</param>
/// <param name="BuilderName">The name of the client or server; <see langword="null"/> for the unnamed one.</param>
/// <param name="Owner">The package that did it.</param>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public readonly record struct SshFeatureRecord(string Seam, string Key, SshFeatureAction Action, SshFeatureScope Scope, string? BuilderName, string Owner);
