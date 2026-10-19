// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// An <see cref="IWorkflowApiClient"/> whose every operation throws, standing in for a client that does not report a
/// transport failure through its response.
/// </summary>
/// <remarks>
/// Built with <see cref="DispatchProxy.Create{T, TProxy}"/>, so an operation added to the interface needs no change here.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "DispatchProxy.Create derives a run-time type from this one.")]
public class ThrowingWorkflowApiClient : DispatchProxy
{
	/// <inheritdoc/>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		=> throw new HttpRequestException("Connection refused.");
}
