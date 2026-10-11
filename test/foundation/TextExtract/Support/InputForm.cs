// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Support;

/// <summary>The ways in which a text can be handed to an extraction (section 8.5 of the TextExtract specification).</summary>
internal enum InputForm
{
	/// <summary><c>Extract(string)</c>.</summary>
	String,

	/// <summary><c>Extract(ReadOnlySpan&lt;char&gt;)</c>.</summary>
	Span,

	/// <summary><c>Extract(TextReader)</c> over a <see cref="StringReader"/>.</summary>
	Reader,

	/// <summary><c>Extract(TextReader)</c> over a reader that delivers one character at a time.</summary>
	CharReader,

	/// <summary><c>ExtractAsync(TextReader)</c> over a <see cref="StringReader"/>.</summary>
	AsyncReader,

	/// <summary><c>ExtractAsync(TextReader)</c> over a reader that delivers one character at a time.</summary>
	AsyncCharReader,
}
