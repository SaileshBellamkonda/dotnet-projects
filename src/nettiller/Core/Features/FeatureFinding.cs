// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// A remark about a feature: information that a registration changed something, or a problem that the host has to fix.
/// </summary>
/// <remarks>
/// <para>
/// A verb writes a finding with <see cref="FeatureRecording.RecordFinding{TBuilder}"/>. The text is fixed text that the package chose: it never repeats a value that came from a device or from a user. The
/// <see cref="FeatureCatalog"/> lists the findings in the order they were recorded, apart from the records.
/// </para>
/// </remarks>
/// <param name="Seam">The id of the seam the finding is about.</param>
/// <param name="Key">The key of the item the finding is about.</param>
/// <param name="Domain">The service key of the builder that recorded the finding, or <see langword="null"/> for the default builder.</param>
/// <param name="Severity">Whether the finding is information or a problem.</param>
/// <param name="Text">The fixed text of the finding.</param>
/// <param name="Owner">The package that recorded the finding: a constant, the full name of its assembly.</param>
public readonly record struct FeatureFinding(string Seam, string Key, string? Domain, FeatureSeverity Severity, string Text, string Owner);
