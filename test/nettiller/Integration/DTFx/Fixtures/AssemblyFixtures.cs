// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.v3;

// The SSH server of the T2 (Docker) tier, a fixture of NetTiller.TestKit. The fixture is created with the assembly but does nothing until a test that needs the server resolves it, so a run that
// filters the Docker tests out never touches Docker. Which tier runs is detected, not switched: a Docker engine that answers runs the tests, none skips them with a reason. The namespace of the fixture
// (GoldBull.NetTiller.TestKit.Fixtures) is imported project-wide by the build file of the test library.
[assembly: AssemblyFixture(typeof(SshTargetFixture))]

// The floor of the thread pool for every host of the run (see ThreadPoolFloor): created before the first test, it raises the floor before the first host starts.
[assembly: AssemblyFixture(typeof(ThreadPoolFloor))]
