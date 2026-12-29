// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Runs the steps of <see cref="IJiraSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
/// <param name="identities">Says who a connection is, for the search of an idempotency key.</param>
/// <param name="recent">Knows the issues that this process created, for that search.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class JiraSteps(
	JiraClient client, JiraIdentities identities, JiraRecentIssues recent, IMeterFactory? meterFactory)
	: JiraStepsBase(client, identities, recent, meterFactory), IJiraSteps;
