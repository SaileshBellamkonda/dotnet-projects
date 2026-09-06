// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The text a read has collected, held in one growing array so that appending a chunk costs the length of the chunk and a pattern can be matched against a span of the tail without a copy.
/// </summary>
/// <remarks>
/// <para>
/// Appending to a string would copy the whole text for every chunk, which is quadratic for the multi-megabyte outputs a limit of 16 Mi characters allows. The buffer doubles, so the work is linear.
/// It belongs to one read engine and is not thread safe.
/// </para>
/// </remarks>
internal sealed class ReadBuffer
{
	private char[] _chars = new char[1024];

	/// <summary>Gets the number of characters held.</summary>
	/// <value>The length of the text.</value>
	internal int Length { get; private set; }

	/// <summary>Gets the text held.</summary>
	/// <value>A span over the text; it is valid until the next change of the buffer.</value>
	internal ReadOnlySpan<char> Span => _chars.AsSpan(0, Length);

	/// <summary>Appends text.</summary>
	/// <param name="text">The text.</param>
	internal void Append(ReadOnlySpan<char> text)
	{
		if (text.IsEmpty)
		{
			return;
		}

		int required = Length + text.Length;
		if (required > _chars.Length)
		{
			Array.Resize(ref _chars, Math.Max(required, _chars.Length * 2));
		}

		text.CopyTo(_chars.AsSpan(Length));
		Length = required;
	}

	/// <summary>Removes and returns the first characters.</summary>
	/// <param name="count">How many characters to take; at most <see cref="Length"/>.</param>
	/// <returns>The characters taken; what follows stays in the buffer.</returns>
	internal string Take(int count)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(count, Length);

		string taken = new(_chars, 0, count);
		int rest = Length - count;
		if (rest > 0)
		{
			Array.Copy(_chars, count, _chars, 0, rest);
		}

		Length = rest;
		ShrinkIfLarge();
		return taken;
	}

	/// <summary>Cuts the text to a length and drops the rest.</summary>
	/// <param name="length">The length to keep; at most <see cref="Length"/>.</param>
	internal void Truncate(int length)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(length);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Length);

		Length = length;
	}

	/// <summary>Drops everything.</summary>
	internal void Clear()
	{
		Length = 0;
		ShrinkIfLarge();
	}

	// An output of many megabytes must not keep its array alive for the life of the session.
	private void ShrinkIfLarge()
	{
		if (_chars.Length > 1 << 20 && Length < _chars.Length / 8)
		{
			char[] smaller = new char[Math.Max(1024, Length * 2)];
			Array.Copy(_chars, smaller, Length);
			_chars = smaller;
		}
	}
}
