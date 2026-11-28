// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// Serializes every test in this project.
/// </summary>
/// <remarks>
/// Mirrors <c>Apps.Workflow.Server.Selenium.Tests</c>' own <c>SeleniumWorkflowCollection</c> for the same
/// reason: <c>WorkflowApiFactory</c> and <c>WorkflowServerFactory</c> configure their hosts through process-global
/// environment variables.
/// </remarks>
[CollectionDefinition(nameof(WasmSeleniumCollection), DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit collection-definition types are named for the collection they define; this is not a collection type.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection definition; must be public for test discovery.")]
public sealed class WasmSeleniumCollection;
