// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// A callback for the approval that keeps what it was asked: the contexts it was given and the tokens it was given, and answers what the test tells it to.
/// </summary>
/// <param name="answer">The answer of the callback, given the context and the token of the call.</param>
internal sealed class CallbackProbe(Func<DeviceOperationContext, CancellationToken, ValueTask<ApprovalDecision?>> answer)
{
	private readonly Lock _gate = new();

	private readonly List<DeviceOperationContext> _contexts = [];

	private readonly List<CancellationToken> _tokens = [];

	/// <summary>Gets the callback to add to the governance of a container.</summary>
	/// <value>A callback that records the call and then answers.</value>
	public ApprovalCallback Callback => AskAsync;

	/// <summary>Gets the contexts that the callback was given, in order.</summary>
	/// <value>The contexts.</value>
	public IReadOnlyList<DeviceOperationContext> Contexts
	{
		get
		{
			lock (_gate)
			{
				return [.. _contexts];
			}
		}
	}

	/// <summary>Gets the tokens that the callback was given, in order.</summary>
	/// <value>The tokens.</value>
	public IReadOnlyList<CancellationToken> Tokens
	{
		get
		{
			lock (_gate)
			{
				return [.. _tokens];
			}
		}
	}

	/// <summary>Creates a probe that answers the same decision whatever it is asked.</summary>
	/// <param name="decision">The decision, or <see langword="null"/> for a callback that answers nothing.</param>
	/// <returns>The probe.</returns>
	public static CallbackProbe Answering(ApprovalDecision? decision) => new((_, _) => ValueTask.FromResult(decision));

	/// <summary>Creates a probe whose callback waits until its token is canceled, without a timer, and then fails with the cancellation.</summary>
	/// <param name="asked">Completed when the callback has been asked.</param>
	/// <param name="canceled">Completed when the callback has seen its token canceled.</param>
	/// <returns>The probe.</returns>
	public static CallbackProbe WaitingForCancellation(TaskCompletionSource asked, TaskCompletionSource canceled)
	{
		ArgumentNullException.ThrowIfNull(asked);
		ArgumentNullException.ThrowIfNull(canceled);

		return new(async (request, token) =>
		{
			TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
			using CancellationTokenRegistration registration = token.Register(static source => ((TaskCompletionSource)source!).TrySetResult(), stopped);
			_ = asked.TrySetResult();
			await stopped.Task;
			_ = canceled.TrySetResult();
			throw new OperationCanceledException(token);
		});
	}

	private ValueTask<ApprovalDecision?> AskAsync(DeviceOperationContext context, CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			_contexts.Add(context);
			_tokens.Add(cancellationToken);
		}

		return answer(context, cancellationToken);
	}
}
