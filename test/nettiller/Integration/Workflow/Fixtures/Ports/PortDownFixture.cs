// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Class fixture that starts one <see cref="WorkflowIntegrationHost"/> for a test class of the PortDown matrix, like <see cref="WorkflowFixture"/>.
/// </summary>
/// <remarks>
/// A PortDown run is several workflows and tens of SSH sessions, and on a platform whose driver pauses for seconds in every session (Huawei) or when a commit is read back for a
/// minute it lasts minutes (see <see cref="PortDownOperations.Deadline"/>). The workflow store renews the lease of a work item while its step or turn runs, so a run that outlives the
/// lease duration is not handed to a second worker, and the host needs no raised lease. The class has a fixture of its own only so that the matrix classes are named for what they are.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class PortDownFixture(NetTillerPostgreSqlFixture postgres) : PostgreSqlHostFixture(postgres);
