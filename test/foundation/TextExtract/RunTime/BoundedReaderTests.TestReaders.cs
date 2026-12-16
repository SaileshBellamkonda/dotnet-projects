// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Running;
using GoldBull.TextExtract.Shared;
using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.FormRuns;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

public sealed partial class BoundedReaderTests
{
	/// <summary>
	/// A reader of the given lines followed by a line that does not end. It does end after a million characters, so that a reading that
	/// is not bounded fails an assertion instead of exhausting the machine.
	/// </summary>
	private sealed class EndlessReader(string head) : TextReader
	{
		private const int CAP = 1_000_000;

		/// <summary>Gets the number of characters handed out.</summary>
		internal int Consumed { get; private set; }

		public override int Peek() => Consumed < CAP ? CharAt(Consumed) : -1;

		public override int Read() => Consumed < CAP ? CharAt(Consumed++) : -1;

		public override int Read(char[] buffer, int index, int count) => Fill(buffer.AsSpan(index, count));

		public override int Read(Span<char> buffer) => Fill(buffer);

		public override Task<int> ReadAsync(char[] buffer, int index, int count) => Task.FromResult(Fill(buffer.AsSpan(index, count)));

		public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default) => new(Fill(buffer.Span));

		private char CharAt(int position) => position < head.Length ? head[position] : 'x';

		private int Fill(Span<char> destination)
		{
			int count = Math.Min(destination.Length, CAP - Consumed);
			for (int i = 0; i < count; i++)
			{
				destination[i] = CharAt(Consumed++);
			}

			return count;
		}
	}

	/// <summary>
	/// A reader over a text that hands out at most a given number of characters for each read, counts what it handed out and the
	/// largest number it was asked for, and refuses to read a line of a text that is not empty.
	/// </summary>
	private sealed class CountingReader(string text, int delivery) : TextReader
	{
		/// <summary>Gets the number of characters handed out.</summary>
		internal int Consumed { get; private set; }

		/// <summary>Gets the largest number of characters one read asked for.</summary>
		internal int LargestRequest { get; private set; }

		public override int Read(char[] buffer, int index, int count) => Fill(buffer.AsSpan(index, count));

		public override int Read(Span<char> buffer) => Fill(buffer);

		public override Task<int> ReadAsync(char[] buffer, int index, int count) => Task.FromResult(Fill(buffer.AsSpan(index, count)));

		public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default) => new(Fill(buffer.Span));

		// An empty text has no first character, so the engine then asks for a line to tell an empty reader from one of lines.
		public override string? ReadLine()
		{
			if (text.Length > 0)
			{
				throw new NotSupportedException("ReadLine must not be used.");
			}

			return null;
		}

		public override Task<string?> ReadLineAsync() => throw new NotSupportedException("ReadLineAsync must not be used.");

		public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
		{
			if (text.Length > 0)
			{
				throw new NotSupportedException("ReadLineAsync must not be used.");
			}

			return new ValueTask<string?>((string?)null);
		}

		private int Fill(Span<char> destination)
		{
			LargestRequest = Math.Max(LargestRequest, destination.Length);
			int count = Math.Min(Math.Min(destination.Length, delivery), text.Length - Consumed);
			text.AsSpan(Consumed, count).CopyTo(destination);
			Consumed += count;
			return count;
		}
	}
}
