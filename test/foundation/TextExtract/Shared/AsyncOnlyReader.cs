// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Shared;

/// <summary>
/// A <see cref="TextReader"/> that can be read only through <see cref="ReadAsync(Memory{char}, CancellationToken)"/>: every other
/// way of reading throws. It proves that <c>ExtractAsync</c> reads through that method, and it records the tokens it was given.
/// </summary>
internal sealed class AsyncOnlyReader : TextReader
{
	private readonly StringReader _inner;
	private readonly List<CancellationToken> _tokens = [];

	/// <summary>Initializes a new instance of the <see cref="AsyncOnlyReader"/> class.</summary>
	/// <param name="text">The text to deliver.</param>
	internal AsyncOnlyReader(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		_inner = new StringReader(text);
	}

	/// <summary>Gets the tokens that <see cref="ReadAsync(Memory{char}, CancellationToken)"/> was called with, in order.</summary>
	internal IReadOnlyList<CancellationToken> Tokens => _tokens;

	/// <summary>Gets a value indicating whether the reader was disposed.</summary>
	internal bool IsDisposed { get; private set; }

	/// <inheritdoc />
	public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
	{
		_tokens.Add(cancellationToken);
		return new ValueTask<int>(_inner.Read(buffer.Span));
	}

	/// <inheritdoc />
	public override int Peek()
	{
		throw new NotSupportedException("Peek must not be used.");
	}

	/// <inheritdoc />
	public override int Read()
	{
		throw new NotSupportedException("The synchronous Read must not be used.");
	}

	/// <inheritdoc />
	public override int Read(char[] buffer, int index, int count)
	{
		throw new NotSupportedException("The synchronous Read must not be used.");
	}

	/// <inheritdoc />
	public override int Read(Span<char> buffer)
	{
		throw new NotSupportedException("The synchronous Read must not be used.");
	}

	/// <inheritdoc />
	public override Task<int> ReadAsync(char[] buffer, int index, int count)
	{
		throw new NotSupportedException("ReadAsync without a token must not be used.");
	}

	/// <inheritdoc />
	public override string? ReadLine()
	{
		throw new NotSupportedException("ReadLine must not be used.");
	}

	/// <inheritdoc />
	public override Task<string?> ReadLineAsync()
	{
		throw new NotSupportedException("ReadLineAsync must not be used.");
	}

	/// <inheritdoc />
	public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
	{
		throw new NotSupportedException("ReadLineAsync must not be used.");
	}

	/// <inheritdoc />
	public override string ReadToEnd()
	{
		throw new NotSupportedException("ReadToEnd must not be used.");
	}

	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			IsDisposed = true;
			_inner.Dispose();
		}

		base.Dispose(disposing);
	}
}
