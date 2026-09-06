// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// One thing a verb did to a feature: which seam and key it touched, what it did, whether the feature belongs to one credential domain or to the container, which domain the builder served, and who did it.
/// </summary>
/// <remarks>
/// <para>
/// A verb writes a record with <see cref="FeatureRecording.RecordFeature{TBuilder}"/> when it registers, removes or changes something. The <see cref="FeatureCatalog"/> keeps every record as the history and adds the
/// records up to the effective view. Seam, key, domain and owner are plain text: the seam and the key are compared ignoring case, the domain and the owner exactly, and the seam, the key and the owner follow the name
/// grammar (one to 64 letters, digits, dots, hyphens or underscores), so a record never holds text that came from a device or from a user.
/// </para>
/// </remarks>
/// <param name="Seam">The well-known id of the seam (see <see cref="FeatureSeams"/>), or the id a package chose for a seam of its own.</param>
/// <param name="Key">The key of the item in the seam: a device type, a protocol name, a scheme, or a name the verb chose.</param>
/// <param name="Action">What the verb did.</param>
/// <param name="Scope">Whether the feature belongs to the credential domain of the builder or to the whole container.</param>
/// <param name="Domain">The service key of the builder that recorded the feature, or <see langword="null"/> for the default builder.</param>
/// <param name="Owner">The package that supplied the verb: a constant, the full name of its assembly, for example <c>GoldBull.NetTiller.Protocol.Ssh</c>.</param>
public readonly record struct FeatureRecord(string Seam, string Key, FeatureAction Action, FeatureScope Scope, string? Domain, string Owner);
