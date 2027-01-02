// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>How the graph, the step panel and the timeline name a node and its state, so that they agree.</summary>
internal static class RunGraphText
{
	/// <summary>Names what a node stands for.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns>The name.</returns>
	public static string KindLabel(RunGraphNodeKind kind) => kind switch
	{
		RunGraphNodeKind.Start => "Start",
		RunGraphNodeKind.End => "End",
		RunGraphNodeKind.ContinuedAsNew => "Continued as new",
		RunGraphNodeKind.Step => "Step",
		RunGraphNodeKind.SubWorkflow => "Sub-workflow",
		RunGraphNodeKind.EntityCall => "Entity call",
		RunGraphNodeKind.EventWait => "Event",
		RunGraphNodeKind.Timer => "Timer",
		RunGraphNodeKind.EntityLock => "Entity lock",
		RunGraphNodeKind.Approval => "Approval",
		_ => "Node",
	};

	/// <summary>Gets the short title of a node: its name, or what it stands for when it has none.</summary>
	/// <param name="node">The node.</param>
	/// <returns>The title.</returns>
	/// <remarks>The start and end nodes carry the workflow's name or none, and are titled by what they are.</remarks>
	public static string Title(RunGraphNode node)
		=> node.Kind is RunGraphNodeKind.Start or RunGraphNodeKind.End or RunGraphNodeKind.ContinuedAsNew || string.IsNullOrWhiteSpace(node.Name)
			? KindLabel(node.Kind)
			: node.Name;

	/// <summary>Names a state, as it is written on its own.</summary>
	/// <param name="state">The state.</param>
	/// <returns>The name.</returns>
	public static string StateLabel(RunGraphNodeState state) => state switch
	{
		RunGraphNodeState.Pending => "Pending",
		RunGraphNodeState.Scheduled => "Scheduled",
		RunGraphNodeState.Waiting => "Waiting",
		RunGraphNodeState.Held => "Held",
		RunGraphNodeState.Completed => "Completed",
		RunGraphNodeState.Failed => "Failed",
		RunGraphNodeState.TimedOut => "Timed out",
		RunGraphNodeState.Terminated => "Terminated",
		RunGraphNodeState.Canceled => "Canceled",
		RunGraphNodeState.ContinuedAsNew => "Continued as new",
		RunGraphNodeState.NotRecorded => "Not recorded",
		RunGraphNodeState.Approved => "Approved",
		RunGraphNodeState.Denied => "Denied",
		RunGraphNodeState.Queued => "Queued",
		RunGraphNodeState.Running => "Running",
		_ => "Unknown",
	};

	/// <summary>Names the state of a node, as it is written on its own.</summary>
	/// <param name="node">The node.</param>
	/// <returns>The name.</returns>
	/// <remarks>An approval that waits for its decision is pending, which is what an approver knows it as.</remarks>
	public static string StateLabel(RunGraphNode node)
		=> node is { Kind: RunGraphNodeKind.Approval, State: RunGraphNodeState.Waiting } ? "Pending" : StateLabel(node.State);

	/// <summary>Names a state, as it is written inside a sentence.</summary>
	/// <param name="state">The state.</param>
	/// <returns>The name in lower case.</returns>
	public static string StateText(RunGraphNodeState state) => state switch
	{
		RunGraphNodeState.Pending => "pending",
		RunGraphNodeState.Scheduled => "scheduled",
		RunGraphNodeState.Waiting => "waiting",
		RunGraphNodeState.Held => "held",
		RunGraphNodeState.Completed => "completed",
		RunGraphNodeState.Failed => "failed",
		RunGraphNodeState.TimedOut => "timed out",
		RunGraphNodeState.Terminated => "terminated",
		RunGraphNodeState.Canceled => "canceled",
		RunGraphNodeState.ContinuedAsNew => "continued as new",
		RunGraphNodeState.NotRecorded => "not recorded",
		RunGraphNodeState.Approved => "approved",
		RunGraphNodeState.Denied => "denied",
		RunGraphNodeState.Queued => "queued",
		RunGraphNodeState.Running => "running",
		_ => "unknown",
	};

	/// <summary>Names the state of a node, as it is written inside a sentence.</summary>
	/// <param name="node">The node.</param>
	/// <returns>The name in lower case.</returns>
	public static string StateText(RunGraphNode node)
		=> node is { Kind: RunGraphNodeKind.Approval, State: RunGraphNodeState.Waiting } ? "pending" : StateText(node.State);

	/// <summary>Gets what is written below the title of a node in a drawing.</summary>
	/// <param name="node">The node.</param>
	/// <returns>The state, with the kind, the attempt of a retry or what is known of a deadline.</returns>
	public static string Detail(RunGraphNode node)
	{
		string state = StateLabel(node);
		if (node.Deadline is { } deadline)
		{
			return deadline.IsExceeded ? $"{state} · Deadline exceeded" : $"{state} · Has a deadline";
		}

		// A fairness key takes the place of the kind, which the icon shows too.
		if (node.FairnessKey is { } key)
		{
			return node.Attempt is > 1
				? string.Create(CultureInfo.InvariantCulture, $"{state} · Attempt {node.Attempt} · Key {key}")
				: $"{state} · Key {key}";
		}

		// A retry says which attempt it is in place of its kind, which its icon shows too.
		if (node.Attempt is > 1)
		{
			return string.Create(CultureInfo.InvariantCulture, $"{state} · Attempt {node.Attempt}");
		}

		string kind = KindLabel(node.Kind);
		return string.Equals(kind, Title(node), StringComparison.Ordinal) ? state : $"{kind} · {state}";
	}

	/// <summary>Gets the name a node is announced with: what it is, its title, its state and, for a retry, the attempt.</summary>
	/// <param name="node">The node.</param>
	/// <returns>The name.</returns>
	public static string AccessibleName(RunGraphNode node)
	{
		string kind = KindLabel(node.Kind);
		string title = Title(node);
		string subject = string.Equals(kind, title, StringComparison.Ordinal) ? title : $"{kind} {title}";

		// A node titled by its own state need not say it twice.
		string name = string.Equals(subject, StateLabel(node), StringComparison.Ordinal) ? subject : $"{subject}, {StateText(node)}";
		if (node.Attempt is > 1)
		{
			name = string.Create(CultureInfo.InvariantCulture, $"{name}, attempt {node.Attempt}");
		}

		return node.FairnessKey is { } key ? $"{name}, fairness key {key}" : name;
	}

	/// <summary>Gets the meaning of a state, which colours it.</summary>
	/// <param name="state">The state.</param>
	/// <returns>The tone.</returns>
	public static UiTone StateColor(RunGraphNodeState state) => state switch
	{
		RunGraphNodeState.Completed or RunGraphNodeState.Approved => UiTone.Success,
		RunGraphNodeState.Failed or RunGraphNodeState.Terminated or RunGraphNodeState.Denied => UiTone.Error,
		RunGraphNodeState.TimedOut => UiTone.Warning,
		RunGraphNodeState.Scheduled or RunGraphNodeState.Waiting or RunGraphNodeState.Held or RunGraphNodeState.Queued => UiTone.Info,
		RunGraphNodeState.ContinuedAsNew or RunGraphNodeState.Running => UiTone.Primary,
		_ => UiTone.Default,
	};

	/// <summary>Gets the icon of a state, so that a state never rests on colour alone.</summary>
	/// <param name="state">The state.</param>
	/// <returns>The icon, a key of <see cref="UiIcons"/>.</returns>
	public static string StateIcon(RunGraphNodeState state) => state switch
	{
		RunGraphNodeState.Pending => UiIcons.NODE_PENDING,
		RunGraphNodeState.Scheduled => UiIcons.NODE_SCHEDULED,
		RunGraphNodeState.Waiting => UiIcons.NODE_WAITING,
		RunGraphNodeState.Held => UiIcons.NODE_HELD,
		RunGraphNodeState.Completed => UiIcons.NODE_COMPLETED,
		RunGraphNodeState.Failed => UiIcons.NODE_FAILED,
		RunGraphNodeState.TimedOut => UiIcons.NODE_TIMED_OUT,
		RunGraphNodeState.Terminated => UiIcons.NODE_TERMINATED,
		RunGraphNodeState.Canceled => UiIcons.NODE_CANCELED,
		RunGraphNodeState.ContinuedAsNew => UiIcons.NODE_CONTINUED_AS_NEW,
		RunGraphNodeState.Approved => UiIcons.NODE_APPROVED,
		RunGraphNodeState.Denied => UiIcons.NODE_DENIED,
		RunGraphNodeState.Queued => UiIcons.NODE_QUEUED,
		RunGraphNodeState.Running => UiIcons.NODE_RUNNING,
		_ => UiIcons.NODE_UNKNOWN,
	};

	/// <summary>Gets the icon of what a node stands for.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns>The icon, a key of <see cref="UiIcons"/>.</returns>
	public static string KindIcon(RunGraphNodeKind kind) => kind switch
	{
		RunGraphNodeKind.Start => UiIcons.NODE_START,
		RunGraphNodeKind.End => UiIcons.NODE_END,
		RunGraphNodeKind.ContinuedAsNew => UiIcons.NODE_CONTINUED_AS_NEW,
		RunGraphNodeKind.Step => UiIcons.NODE_STEP,
		RunGraphNodeKind.SubWorkflow => UiIcons.NODE_SUB_WORKFLOW,
		RunGraphNodeKind.EntityCall => UiIcons.NODE_ENTITY_CALL,
		RunGraphNodeKind.EventWait => UiIcons.NODE_EVENT_WAIT,
		RunGraphNodeKind.Timer => UiIcons.NODE_TIMER,
		RunGraphNodeKind.Approval => UiIcons.NODE_APPROVAL,
		_ => UiIcons.NODE_ENTITY_LOCK,
	};

	/// <summary>Writes a number of bytes.</summary>
	/// <param name="bytes">The number of bytes.</param>
	/// <returns>The text, for example <c>12 B</c> or <c>1.5 KB</c>.</returns>
	public static string Size(long bytes) => bytes switch
	{
		< 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes} B"),
		< 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024d:0.#} KB"),
		_ => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024d):0.#} MB"),
	};

	/// <summary>Writes how long something took.</summary>
	/// <param name="length">The length of time; a negative one counts as none.</param>
	/// <returns>The text, for example <c>250 ms</c> or <c>2 min 5 s</c>.</returns>
	public static string Duration(TimeSpan length)
	{
		if (length < TimeSpan.Zero)
		{
			length = TimeSpan.Zero;
		}

		if (length < TimeSpan.FromSeconds(1))
		{
			return string.Create(CultureInfo.InvariantCulture, $"{(int)length.TotalMilliseconds} ms");
		}

		if (length < TimeSpan.FromMinutes(1))
		{
			return string.Create(CultureInfo.InvariantCulture, $"{length.TotalSeconds:0.##} s");
		}

		if (length < TimeSpan.FromHours(1))
		{
			return string.Create(CultureInfo.InvariantCulture, $"{length.Minutes} min {length.Seconds} s");
		}

		return length < TimeSpan.FromDays(1)
			? string.Create(CultureInfo.InvariantCulture, $"{length.Hours} h {length.Minutes} min")
			: string.Create(CultureInfo.InvariantCulture, $"{(int)length.TotalDays} d {length.Hours} h");
	}
}
