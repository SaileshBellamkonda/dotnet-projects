// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// The fakes of one more task hub that <see cref="WorkflowApiFactory.StartOnRealKestrelServer"/> registers beside those of its
/// first hub.
/// </summary>
/// <param name="Name">The hub; it must also be configured, see <see cref="WorkflowApiFactory.WithTaskHubs"/>.</param>
/// <param name="Store">The fake the hub reads from.</param>
/// <param name="Client">The fake the hub writes through.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Reused from Workflow.Store.Http.Tests and the workflow Selenium projects via ProjectReference.")]
public sealed record WorkflowApiExtraHub(string Name, FakeWorkflowStore Store, FakeWorkflowClient Client);
