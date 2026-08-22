// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The two halves of the change feed's wire format that live in C#: the name of a hub's channel and the reading of a
/// notification, each mirroring a function of <c>workflow.pgsql</c>.
/// </summary>
internal static class ChangeNotifications
{
	/// <summary>
	/// Computes the <c>LISTEN</c> channel of a hub's change feed, mirroring <c>WORKFLOW.FN_CHANGE_CHANNEL</c>.
	/// </summary>
	/// <param name="hubName">The hub.</param>
	/// <returns>The channel name.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="hubName"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Not the work-available channel (<c>WORKFLOW.FN_NOTIFY_CHANNEL</c>): a different prefix and a different hash input,
	/// so no worker is woken by a change and no watcher by new work. The prefix cannot be mistaken for the hash that follows
	/// the other one, because <c>change_</c> holds characters no hexadecimal digit does. At 48 characters it is within
	/// PostgreSQL's identifier limit of 63.
	/// </remarks>
	[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms",
		Justification = "MD5 is used only to derive a deterministic, collision-resistant channel name, never for a security purpose, and must exactly match WORKFLOW.FN_CHANGE_CHANNEL's own MD5(...) computation, which this mirrors.")]
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase",
		Justification = "Lowercase is required here: PostgreSQL's MD5() built-in always returns lowercase hex, and this must byte-for-byte match WORKFLOW.FN_CHANGE_CHANNEL's channel name for LISTEN/NOTIFY to agree.")]
	internal static string ComputeChannelName(string hubName)
	{
		ArgumentNullException.ThrowIfNull(hubName);

		byte[] hash = System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes($"{hubName}:change"));
		return "workflow_change_" + Convert.ToHexString(hash).ToLowerInvariant();
	}

	/// <summary>
	/// Reads the text of a notification of the change channel, as <c>WORKFLOW.FN_CHANGE_PAYLOAD</c> wrote it.
	/// </summary>
	/// <param name="payload">The notification's text.</param>
	/// <returns>
	/// The change it carries, or <see langword="null"/> when the text is not a change this version understands: not JSON,
	/// no instance, or a kind it has no name for. A caller that gets <see langword="null"/> cannot tell which instance
	/// changed, and asks its watchers to read again.
	/// </returns>
	/// <remarks>
	/// Never throws: it runs on the thread that reads the connection, where an exception would drop it. A payload of a
	/// newer schema, with a kind this reader does not know, is handled like any other it cannot read.
	/// </remarks>
	internal static WorkflowChange? TryParse(string? payload)
	{
		if (string.IsNullOrEmpty(payload))
		{
			return null;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(payload);
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object
				|| !TryGetString(root, "instanceId", out string instanceId)
				|| instanceId.Length == 0
				|| !TryGetString(root, "kind", out string kindName)
				|| !TryParseKind(kindName, out WorkflowChangeKind kind))
			{
				return null;
			}

			_ = TryGetString(root, "executionId", out string executionId);
			return new WorkflowChange { InstanceId = instanceId, ExecutionId = executionId, Kind = kind };
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static bool TryGetString(JsonElement element, string name, out string value)
	{
		if (element.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.String)
		{
			value = property.GetString() ?? string.Empty;
			return true;
		}

		value = string.Empty;
		return false;
	}

	/// <summary>Maps the kind a notification names, by name, to a change kind. <see cref="WorkflowChangeKind.ResyncRequired"/> is never named by the database.</summary>
	private static bool TryParseKind(string name, out WorkflowChangeKind kind)
	{
		switch (name)
		{
			case "Created":
				kind = WorkflowChangeKind.Created;
				return true;
			case "Checkpointed":
				kind = WorkflowChangeKind.Checkpointed;
				return true;
			case "StepClaimed":
				kind = WorkflowChangeKind.StepClaimed;
				return true;
			case "StepCompleted":
				kind = WorkflowChangeKind.StepCompleted;
				return true;
			case "StepAbandoned":
				kind = WorkflowChangeKind.StepAbandoned;
				return true;
			case "ApprovalResolved":
				kind = WorkflowChangeKind.ApprovalResolved;
				return true;
			default:
				kind = WorkflowChangeKind.ResyncRequired;
				return false;
		}
	}
}
