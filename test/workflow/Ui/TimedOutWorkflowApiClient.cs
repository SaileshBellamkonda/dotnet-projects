// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// An <see cref="IWorkflowApiClient"/> whose every operation fails the way the request timeout of the client does: with an
/// <see cref="HttpRequestException"/> whose inner exception is a <see cref="WorkflowApiTimeoutException"/>, and which counts the calls.
/// </summary>
/// <remarks>
/// The shape is that of <c>WorkflowApiTimeoutHandler</c>; the tests of the client prove that the handler throws it. A client that
/// throws, as a host's own decorator would, shows the generic text of an API that cannot be reached on the screens that read
/// it through a call, because that text is built from the response and a call that threw has none; the real client answers with
/// a response that carries the failure, and the tests of the host show what the screens say then. Built with
/// <see cref="DispatchProxy.Create{T, TProxy}"/>, so an operation added to the interface needs no change here.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "DispatchProxy.Create derives a run-time type from this one.")]
public class TimedOutWorkflowApiClient : DispatchProxy
{
	private int _calls;

	/// <summary>Gets how many operations were called.</summary>
	public int Calls => Volatile.Read(ref _calls);

	/// <inheritdoc/>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		Interlocked.Increment(ref _calls);

		WorkflowApiTimeoutException timeout = new(TimeSpan.FromSeconds(30), null);

		throw new HttpRequestException(timeout.Message, timeout);
	}
}
