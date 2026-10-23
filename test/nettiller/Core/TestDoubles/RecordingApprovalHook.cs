// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="IApprovalHook"/> that records every request and answers as the test says: an allowance by default, a fixed decision, an exception thrown at once or later, or whatever a handler computes.
/// </summary>
/// <remarks>
/// <para>
/// The handler is the way to build a hook that hangs, ignores its token or honours it. A request is recorded before anything else happens, so a test sees it even when the hook throws.
/// </para>
/// </remarks>
internal class RecordingApprovalHook : IApprovalHook
{
	private readonly Lock _gate = new();

	private readonly List<DeviceOperationContext> _contexts = [];

	private readonly List<CancellationToken> _tokens = [];

	private readonly List<string?> _activities = [];

	/// <summary>Gets or sets the log that receives <see cref="Name"/> each time the hook is asked, or <see langword="null"/> for none.</summary>
	public EventLog? Log { get; set; }

	/// <summary>Gets or sets the name the hook writes to <see cref="Log"/>.</summary>
	public string Name { get; set; } = "hook";

	/// <summary>Gets or sets the answer, which is an allowance unless a test sets another.</summary>
	public ApprovalDecision? Decision { get; set; } = ApprovalDecision.Allow();

	/// <summary>Gets or sets an exception that is thrown from the call itself.</summary>
	public Exception? ThrowsSynchronously { get; set; }

	/// <summary>Gets or sets an exception that the task of the call faults with.</summary>
	public Exception? Faults { get; set; }

	/// <summary>Gets or sets a function that computes the answer; it wins over the other members.</summary>
	public Func<DeviceOperationContext, CancellationToken, ValueTask<ApprovalDecision>>? Handler { get; set; }

	/// <summary>Gets a snapshot of the contexts the hook was asked about, in order.</summary>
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

	/// <summary>Gets a snapshot of the tokens the requests carried, in order.</summary>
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

	/// <summary>Gets the name of the span that was current when each request arrived, or <see langword="null"/> when none was.</summary>
	public IReadOnlyList<string?> Activities
	{
		get
		{
			lock (_gate)
			{
				return [.. _activities];
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			_contexts.Add(context);
			_tokens.Add(cancellationToken);
			_activities.Add(Activity.Current?.OperationName);
		}

		Log?.Add(Name);
		if (Handler is { } handler)
		{
			return handler(context, cancellationToken);
		}

		if (ThrowsSynchronously is { } thrown)
		{
			throw thrown;
		}

		if (Faults is { } fault)
		{
			return new ValueTask<ApprovalDecision>(Task.FromException<ApprovalDecision>(fault));
		}

		return ValueTask.FromResult(Decision!);
	}
}
