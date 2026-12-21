// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The version of one schema in a database, beside the version the scripts can bring it to.
/// </summary>
/// <param name="Schema">The name of the schema.</param>
/// <param name="Installed">The version the database reports, or 0 when the schema or its <c>get_version()</c> does not exist.</param>
/// <param name="Available">The number of the last script of the schema.</param>
internal sealed record SchemaStatus(string Schema, int Installed, int Available);
