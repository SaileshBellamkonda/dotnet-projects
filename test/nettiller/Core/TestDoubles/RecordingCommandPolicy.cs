// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="ICommandPolicy"/> that records every evaluation and answers as the test says: an allowance by default, a fixed decision, an exception, or whatever a handler computes.
/// </summary>
internal class RecordingCommandPolicy : ICommandPolicy
{
	private readonly Lock _gate = new();

	private readonly List<(DeviceOperationKind Kind, string[] Commands)> _evaluations = [];

	private readonly List<PolicyContext> _contexts = [];

	/// <summary>Gets or sets the log that receives <see cref="Name"/> each time the policy is asked, or <see langword="null"/> for none.</summary>
	public EventLog? Log { get; set; }

	/// <summary>Gets or sets the name the policy writes to <see cref="Log"/>.</summary>
	public string Name { get; set; } = "policy";

	/// <summary>Gets or sets the answer, which is an allowance unless a test sets another.</summary>
	public CommandPolicyDecision? Decision { get; set; } = CommandPolicyDecision.Allow();

	/// <summary>Gets or sets an exception that is thrown from the call.</summary>
	public Exception? Throws { get; set; }

	/// <summary>Gets a snapshot of the evaluations, in order, each with the kind and a copy of the commands.</summary>
	public IReadOnlyList<(DeviceOperationKind Kind, string[] Commands)> Evaluations
	{
		get
		{
			lock (_gate)
			{
				return [.. _evaluations];
			}
		}
	}

	/// <summary>Gets a snapshot of the contexts the policy was given, in order, one for each evaluation.</summary>
	public IReadOnlyList<PolicyContext> Contexts
	{
		get
		{
			lock (_gate)
			{
				return [.. _contexts];
			}
		}
	}

	/// <inheritdoc/>
	public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)
	{
		lock (_gate)
		{
			_evaluations.Add((context.Kind, [.. commands]));
			_contexts.Add(context);
		}

		Log?.Add(Name);
		return Throws is { } thrown ? throw thrown : Decision!;
	}
}
