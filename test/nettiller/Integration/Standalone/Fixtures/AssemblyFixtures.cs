// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// The SSH server of the T2 (Docker) tier. The fixture is created with the assembly but does nothing until a test that needs the server resolves it, so a run that
// filters the Docker tests out never touches Docker. Which tier runs is detected, not switched: a Docker engine that answers runs the tests, none skips them with a reason.
[assembly: AssemblyFixture(typeof(SshTargetFixture))]
