// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// A feature that a package needs: the seam and the key it must find in the credential domain of the builder that stated the requirement.
/// </summary>
/// <param name="Seam">The id of the seam; it passed <see cref="FeatureNames.IsValidName"/>.</param>
/// <param name="Key">The key of the item; it passed <see cref="FeatureNames.IsValidName"/>.</param>
/// <param name="Domain">The service key of the builder that stated the requirement, or <see langword="null"/> for the default builder.</param>
internal readonly record struct FeatureRequirement(string Seam, string Key, string? Domain);
