// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

using Xunit.v3;

// The SSH server of the Docker-tier tests in this folder, a fixture of NetTiller.TestKit. The fixture is created with the assembly but does nothing until a test that needs the server resolves it, so a
// run that filters the Docker tests out never touches Docker. Which tier runs is detected, not switched: a Docker engine that answers runs the tests, none skips them with a reason.
[assembly: AssemblyFixture(typeof(SshTargetFixture))]
