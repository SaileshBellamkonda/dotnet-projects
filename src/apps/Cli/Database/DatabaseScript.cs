// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// One schema script.
/// </summary>
/// <param name="Schema">The schema the script belongs to, which is also the name of its folder.</param>
/// <param name="Number">The number of the script within its schema, starting at 1.</param>
/// <param name="Path">The path of the script in its source, of the form <c>schema/nnnnn-slug.pgsql</c>.</param>
internal sealed record DatabaseScript(string Schema, int Number, string Path);
