// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// A value that a Value line declared and the importer accepted.
/// </summary>
/// <param name="Name">The name of the value, exactly as written.</param>
/// <param name="Suffix">
/// The translated text that followed the first group of the value regex; it is empty for all but one value of the
/// bundled collection and is appended after every reference to the value.
/// </param>
internal sealed record LegacyValue(string Name, string Suffix);
