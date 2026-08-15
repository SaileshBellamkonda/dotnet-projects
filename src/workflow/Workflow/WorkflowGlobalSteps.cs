// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Workflow;

/// <summary>
/// Names the global steps: the steps the engine computes itself, inside the workflow turn.
/// </summary>
/// <remarks>
/// <para>
/// A workflow calls a global step like any step, through
/// <see cref="WorkflowRunContext.ScheduleStep{TResult}(string, string?, object?[])"/> or an extension method built on it,
/// with the name of the call and then its input as the parameters. Nothing is queued and no step record is written: the
/// result is computed once, kept on the record of the turn that computed it and returned to every later replay.
/// </para>
/// <para>
/// Global steps are synchronous functions: no I/O, no effect outside the workflow, and a result that depends only on
/// values that are the same in every replay.
/// </para>
/// </remarks>
public static class WorkflowGlobalSteps
{
	/// <summary>The prefix reserved for global steps.</summary>
	/// <value>The constant string value "$global/".</value>
	/// <remarks>No step of a host may be registered under a name that starts with it, in any casing.</remarks>
	public const string PREFIX = "$global/";

	/// <summary>The global step that hashes a value for the workflow.</summary>
	/// <value>The constant string value "$global/Hash".</value>
	public const string HASH = PREFIX + "Hash";

	/// <summary>The wire name of the member of a turn record that holds the results.</summary>
	private const string RESULTS_MEMBER = "globalResults";

	/// <summary>The longest name a call may have, which bounds what each call adds to the turn record.</summary>
	internal const int MAX_CALL_NAME_LENGTH = 128;

	/// <summary>The most results one turn may compute.</summary>
	internal const int MAX_RESULTS_PER_TURN = 10_000;

	/// <summary>Removes the global step results from the stored text of a history record, for a reader that must not see them.</summary>
	/// <param name="historyRecord">The stored text of one history record.</param>
	/// <returns>
	/// The text of a turn record without its results member, every other byte unchanged; any other text, one that is not
	/// JSON included, as the same instance.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="historyRecord"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Global step results are kept for the workers that replay a history, and for nobody else: whatever else reads
	/// stored history, a management API or a file written for a person, passes each record through here first. The routes
	/// a worker reads its store through pass records unchanged.
	/// </para>
	/// </remarks>
	public static string RemoveResults(string historyRecord)
	{
		ArgumentNullException.ThrowIfNull(historyRecord);

		// Spares every other record the parse.
		if (!historyRecord.Contains(RESULTS_MEMBER, StringComparison.OrdinalIgnoreCase))
		{
			return historyRecord;
		}

		byte[] utf8 = Encoding.UTF8.GetBytes(historyRecord);
		List<(int Start, int End, bool IsResults)> members = [];
		bool isTurn = false;
		try
		{
			Utf8JsonReader reader = new(utf8);
			if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
			{
				return historyRecord;
			}

			while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
			{
				int start = (int)reader.TokenStartIndex;
				string name = reader.GetString()!;
				reader.Read();
				if (string.Equals(name, "eventType", StringComparison.OrdinalIgnoreCase))
				{
					isTurn = reader.TokenType == JsonTokenType.String
						&& string.Equals(reader.GetString(), nameof(WorkflowEventType.TurnStarted), StringComparison.OrdinalIgnoreCase);
				}

				reader.Skip();
				members.Add((start, (int)reader.BytesConsumed, string.Equals(name, RESULTS_MEMBER, StringComparison.OrdinalIgnoreCase)));
			}

			// Reads past the object, so that text which only starts like JSON counts as what it is.
			while (reader.Read())
			{
			}
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			return historyRecord;
		}

		if (!isTurn || !members.Exists(static member => member.IsResults))
		{
			return historyRecord;
		}

		// What precedes the first member and follows the last, and between them each kept member with the separator
		// that stood before it.
		using MemoryStream kept = new(utf8.Length);
		kept.Write(utf8.AsSpan(0, members[0].Start));
		bool isFirst = true;
		for (int index = 0; index < members.Count; index++)
		{
			(int start, int end, bool isResults) = members[index];
			if (isResults)
			{
				continue;
			}

			int from = isFirst ? start : members[index - 1].End;
			kept.Write(utf8.AsSpan(from, end - from));
			isFirst = false;
		}

		kept.Write(utf8.AsSpan(members[^1].End));
		return Encoding.UTF8.GetString(kept.GetBuffer(), 0, (int)kept.Length);
	}

	/// <summary>Determines whether a step name belongs to the global steps.</summary>
	/// <param name="stepName">The step name.</param>
	/// <returns><see langword="true"/> when <paramref name="stepName"/> starts with <see cref="PREFIX"/>, in any casing.</returns>
	internal static bool IsReserved(string? stepName) => stepName?.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase) == true;

	/// <summary>Computes the value of <see cref="HASH"/>.</summary>
	/// <param name="instance">The identity of the instance and execution making the call.</param>
	/// <param name="taskId">The task id of the call.</param>
	/// <param name="time">The workflow's durable time at the call.</param>
	/// <param name="name">The name of the call.</param>
	/// <param name="canonicalInput">The input as canonical JSON; <c>null</c> when there is none.</param>
	/// <returns>The SHA-256 over the fields, as 64 lower-case hexadecimal characters.</returns>
	/// <remarks>
	/// Each field is preceded by its length, so that no two lists of fields hash alike. The layout is fixed: stored
	/// values outlive a change of it, so a changed layout takes a new label.
	/// </remarks>
	internal static string ComputeHash(WorkflowInstanceId instance, int taskId, DateTime time, string name, string canonicalInput)
	{
		Span<byte> number = stackalloc byte[sizeof(long)];
		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

		Append(hash, "GoldBull.Workflow.Hash/V1"u8);
		Append(hash, Encoding.UTF8.GetBytes(instance.InstanceId));
		Append(hash, Encoding.UTF8.GetBytes(instance.ExecutionId ?? string.Empty));
		BinaryPrimitives.WriteInt32BigEndian(number, taskId);
		Append(hash, number[..sizeof(int)]);
		BinaryPrimitives.WriteInt64BigEndian(number, time.Ticks);
		Append(hash, number);
		Append(hash, Encoding.UTF8.GetBytes(name));
		Append(hash, string.Equals(canonicalInput, "null", StringComparison.Ordinal) ? [] : SHA256.HashData(Encoding.UTF8.GetBytes(canonicalInput)));

		return Convert.ToHexStringLower(hash.GetHashAndReset());

		static void Append(IncrementalHash hash, ReadOnlySpan<byte> field)
		{
			Span<byte> length = stackalloc byte[sizeof(int)];
			BinaryPrimitives.WriteInt32BigEndian(length, field.Length);
			hash.AppendData(length);
			hash.AppendData(field);
		}
	}
}
