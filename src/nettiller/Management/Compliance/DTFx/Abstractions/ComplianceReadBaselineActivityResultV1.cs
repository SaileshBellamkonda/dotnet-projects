// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// The version that the archive held for a device before it was scanned.
/// </summary>
/// <param name="VersionId">The id of the latest version, or <see langword="null"/> when the archive held none.</param>
public sealed record ComplianceReadBaselineActivityResultV1(string? VersionId) : BaseResult;
