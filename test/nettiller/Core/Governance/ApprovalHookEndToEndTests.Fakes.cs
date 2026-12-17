// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class ApprovalHookEndToEndTests
{
	/// <summary>A session write gate that records the requests it is asked about and the moment it is asked, and answers with the decision it was given.</summary>
	/// <param name="log">The log that receives <c>gate</c> each time the gate is asked.</param>
	/// <param name="decision">The answer.</param>
	private sealed class LoggingGate(EventLog log, CommandPolicyDecision decision) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		/// <summary>Gets the requests the gate was asked about, in order.</summary>
		public IReadOnlyList<WriteGateRequest> Requests => _requests;

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			log.Add("gate");
			_requests.Add(request);
			return ValueTask.FromResult(decision);
		}
	}

	private sealed class SecondHook : RecordingApprovalHook;

	private sealed class ThirdHook : RecordingApprovalHook;

	private static RecordingApprovalHook New(List<RecordingApprovalHook> created)
	{
		RecordingApprovalHook hook = new();
		created.Add(hook);
		return hook;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class LoggingFilter(EventLog log) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			log.Add("filter:before");
			try
			{
				return await continuation(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				log.Add("filter:after");
			}
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class SecondLoggingFilter(EventLog log) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			log.Add("second:before");
			try
			{
				return await continuation(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				log.Add("second:after");
			}
		}
	}
}
