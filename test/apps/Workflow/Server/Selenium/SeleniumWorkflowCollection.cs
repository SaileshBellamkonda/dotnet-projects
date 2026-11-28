// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// Serializes every test in this project.
/// </summary>
/// <remarks>
/// Both <c>WorkflowApiFactory</c> and <c>WorkflowServerFactory</c> configure their hosts through environment
/// variables, which are process-global. Running tests in parallel would let one test's settings decide another's
/// host. Each test still gets its own pair of hosts on their own dynamically assigned Kestrel ports, started fresh
/// and disposed at the end of the test — serialization only means one test's "set env vars, build, tear down env
/// vars" window cannot overlap another's.
/// </remarks>
[CollectionDefinition(nameof(SeleniumWorkflowCollection), DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit collection-definition types are named for the collection they define; this is not a collection type.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection definition; must be public for test discovery.")]
public sealed class SeleniumWorkflowCollection;
