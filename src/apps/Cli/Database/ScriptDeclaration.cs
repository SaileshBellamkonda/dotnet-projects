// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// A script together with what the schema file declares about it.
/// </summary>
/// <param name="Script">The script.</param>
/// <param name="Requires">
/// The names of the scripts that must have run before this one. The previous script of the same schema is included.
/// </param>
/// <param name="Repairs">
/// The names of the repair scripts of the schemas that this script breaks, at most one for each schema.
/// </param>
internal sealed record ScriptDeclaration(DatabaseScript Script, IReadOnlyList<string> Requires, IReadOnlyList<string> Repairs);
