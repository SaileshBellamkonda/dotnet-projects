// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Bounds the parsed records that one activity invocation returns, by count and by size.
/// </summary>
/// <remarks>
/// <para>
/// The output caps (<see cref="NetTillerActivityOptions.MaxOutputLength"/>, <see cref="NetTillerActivityOptions.MaxBatchOutputLength"/>) bound the
/// raw text of a result, but the parser reads the full, uncapped output and a result may return the records instead of the text, so the
/// records need a limit of their own to keep a result small enough for the orchestration history: <see cref="NetTillerActivityOptions.MaxParsedRecords"/>
/// and <see cref="NetTillerActivityOptions.MaxParsedLength"/>. One budget belongs to one invocation, so the commands of a batch share it.
/// </para>
/// <para>
/// A record is kept whole or not at all. The size of a record is the number of characters in its keys and values, plus a fixed allowance per
/// entry for the punctuation that serializing it adds, an estimate of the serialized size that does not depend on the serializer.
/// </para>
/// </remarks>
internal sealed class ParsedRecordBudget
{
	// The quotes, colon, and comma that the JSON form of one key and one value adds; an estimate, kept deliberately generous.
	internal const int ENTRY_OVERHEAD = 6;

	private readonly int _maxRecords;
	private readonly long _maxLength;
	private int _records;
	private long _length;
	private bool _exhausted;

	/// <summary>
	/// Initializes a new instance of the <see cref="ParsedRecordBudget"/> class.
	/// </summary>
	/// <param name="maxRecords">The maximum number of records; at least 1.</param>
	/// <param name="maxLength">The maximum estimated size, in characters; at least 1.</param>
	public ParsedRecordBudget(int maxRecords, int maxLength)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxRecords, 1);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);

		_maxRecords = maxRecords;
		_maxLength = maxLength;
	}

	/// <summary>
	/// Estimates the serialized size of a record.
	/// </summary>
	/// <param name="record">The record.</param>
	/// <returns>The number of characters in its keys and values plus <see cref="ENTRY_OVERHEAD"/> per entry.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="record"/> is <see langword="null"/>.</exception>
	public static long Measure(DeviceParsedRecordV2 record)
	{
		ArgumentNullException.ThrowIfNull(record);

		long length = 0;
		foreach (KeyValuePair<string, string> pair in record.Values)
		{
			length += pair.Key.Length + (pair.Value?.Length ?? 0) + ENTRY_OVERHEAD;
		}

		foreach (KeyValuePair<string, List<string>> pair in record.ListValues)
		{
			length += pair.Key.Length + ENTRY_OVERHEAD;
			foreach (string item in pair.Value)
			{
				length += (item?.Length ?? 0) + ENTRY_OVERHEAD;
			}
		}

		return length;
	}

	/// <summary>
	/// Takes a record from the budget when it fits.
	/// </summary>
	/// <param name="record">The record.</param>
	/// <returns>
	/// <see langword="true"/> when the record is within both limits, and it is counted; <see langword="false"/> when it is not, and then
	/// the budget is spent for good (a later record is refused whatever its size, so a batch never returns a record after one that was
	/// dropped) and the caller stops and reports the result as truncated.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="record"/> is <see langword="null"/>.</exception>
	public bool TryTake(DeviceParsedRecordV2 record)
	{
		ArgumentNullException.ThrowIfNull(record);

		if (_exhausted)
		{
			return false;
		}

		long length = Measure(record);
		if (_records >= _maxRecords || _length + length > _maxLength)
		{
			_exhausted = true;
			return false;
		}

		_records++;
		_length += length;
		return true;
	}
}
