// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.Workflow;

using Xunit.v3;

// The containerlab lab of the kernel-backed PortDown suite. The fixture is created with the assembly but deploys nothing until a Docker-tagged test asks for the lab, so a run that filters the Docker
// tier out never touches Docker. Which tier runs is detected, not switched: a Docker engine that answers runs the tests, none skips them with a reason.
[assembly: AssemblyFixture(typeof(KernelLabFixture))]
