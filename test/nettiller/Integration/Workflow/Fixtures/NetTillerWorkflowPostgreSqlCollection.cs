// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Groups the test classes of this assembly that must run one after the other. The PostgreSQL container itself is the <see cref="NetTillerPostgreSqlFixture"/> assembly fixture,
/// shared by every class including those that run in parallel; each class (or test) is isolated by its own uniquely-named hub (see <see cref="WorkflowIntegrationHost"/>).
/// </summary>
[CollectionDefinition(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection-definition marker type; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit's own convention for a collection-definition marker type is an '*Collection' suffix.")]
public sealed class NetTillerWorkflowPostgreSqlCollection;
