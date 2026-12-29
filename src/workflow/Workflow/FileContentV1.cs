// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>The content a step works on: the text itself, or the path of a file that holds it.</summary>
/// <remarks>Exactly one of the two is set. The rule also holds when the record is read from JSON.</remarks>
/// <param name="Text">The content. It may be empty.</param>
/// <param name="LocalPath">The path of the file on the worker. A step confines it to its configured roots.</param>
/// <exception cref="ArgumentException">Thrown when both or neither are set, or <paramref name="LocalPath"/> is blank.</exception>
public sealed record FileContentV1(string? Text, string? LocalPath)
{
	/// <summary>Gets the content.</summary>
	/// <value>The text, or <see langword="null"/> when the content is in a file.</value>
	public string? Text { get; } = IsExactlyOne(Text, LocalPath)
		? Text
		: throw new ArgumentException("Exactly one of FileContentV1.Text and FileContentV1.LocalPath must be set, and a path must not be blank.");

	/// <summary>Gets the path of the file that holds the content.</summary>
	/// <value>The path, or <see langword="null"/> when the content is the text.</value>
	public string? LocalPath { get; } = LocalPath;

	private static bool IsExactlyOne(string? text, string? localPath)
		=> text is null ? !string.IsNullOrWhiteSpace(localPath) : localPath is null;
}
