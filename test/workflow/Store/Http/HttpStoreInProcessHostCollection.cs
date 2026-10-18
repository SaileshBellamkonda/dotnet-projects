// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Serializes the tests of this project that host the API in process over a fake store, without a container.
/// </summary>
/// <remarks>
/// <see cref="GoldBull.Workflow.Api.WorkflowApiFactory"/> configures the host through environment variables, which are
/// process-global, so two classes that start it must not run at once. The collection that does this for the tests of
/// <c>Workflow.Api.Tests</c> is not seen from this assembly (xUnit collections do not cross test-assembly boundaries),
/// and <see cref="HttpStorePostgreSqlCollection"/> would start a container.
/// </remarks>
[CollectionDefinition(nameof(HttpStoreInProcessHostCollection), DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection-definition marker type; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit's own convention for a collection-definition marker type is an '*Collection' suffix.")]
public sealed class HttpStoreInProcessHostCollection;
