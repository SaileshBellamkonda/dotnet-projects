// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.Workflow;

// The PostgreSQL server of this project. The fixture is created with the assembly but does nothing until a test asks for a database, so a run that filters the Docker tiers out never
// touches Docker. Which tier runs is detected, not switched: a Docker engine that answers runs the tests, none skips them with a reason.
[assembly: AssemblyFixture(typeof(NetTillerPostgreSqlFixture))]

// The SSH server of the T2 (Docker) tier, from the shared test library. It is created with the assembly but does nothing until a test that needs the server resolves it.
[assembly: AssemblyFixture(typeof(SshTargetFixture))]
