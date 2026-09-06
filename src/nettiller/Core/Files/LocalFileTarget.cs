// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// The confined local destination of a download.
/// </summary>
/// <param name="FullPath">The canonical full path, strictly below the transfer root.</param>
/// <param name="Exists">Whether a file already exists there.</param>
internal readonly record struct LocalFileTarget(string FullPath, bool Exists);
