// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// Reads again what a screen shows, because the API said so or a timer ran out.
/// </summary>
/// <param name="reason">Why the screen is asked to read.</param>
/// <param name="cancellationToken">A token that is canceled when the subscription ends because the tab leaves the instance.</param>
/// <returns>A task completing with whether the screen still wants to follow the instance.</returns>
/// <remarks>
/// <para>
/// The handler runs on a thread of the service, never at the same time as another handler of the same tab, and a
/// component moves to its own context with <c>InvokeAsync</c>. It never throws for a read that failed: the screen shows
/// what failed and waits for the next refresh. A handler that throws anyway is logged and asked again.
/// </para>
/// </remarks>
public delegate Task<WorkflowLiveFollow> WorkflowLiveRefreshHandler(WorkflowLiveRefreshReason reason, CancellationToken cancellationToken);
