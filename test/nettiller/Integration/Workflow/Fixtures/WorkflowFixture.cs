// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Class fixture that starts one <see cref="WorkflowIntegrationHost"/> with the default credential domains for a test class, so the tests of a class share one worker and
/// no other class can see their workflows. The database is the shared <see cref="NetTillerPostgreSqlFixture"/>; the host has a hub of its own.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class WorkflowFixture(NetTillerPostgreSqlFixture postgres) : PostgreSqlHostFixture(postgres);
