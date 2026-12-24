// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// A rule pack that a host registered: its bytes, which are read once, so that the pack the host starts with is the one that was checked at registration.
/// </summary>
/// <param name="Id">The identifier of the pack.</param>
/// <param name="Sha256">The hash of the bytes.</param>
/// <param name="Content">The bytes.</param>
internal sealed record ComplianceRulePackRegistration(string Id, string Sha256, byte[] Content);

/// <summary>
/// The directory of the file sink of a builder.
/// </summary>
/// <param name="Path">The absolute path of the directory.</param>
internal sealed record JsonFileSinkDirectory(string Path);

/// <summary>
/// An options type without settings, whose validation builds the registered packs when the host starts.
/// </summary>
internal sealed class ComplianceRulePackCheck;
