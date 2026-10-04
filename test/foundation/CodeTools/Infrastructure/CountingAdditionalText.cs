// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.CodeTools;

/// <summary>
/// An <see cref="AdditionalText"/> that counts how often its content is read, so a test can tell whether the generator opened a file.
/// </summary>
/// <param name="path">The path the generator sees.</param>
/// <param name="text">The file content.</param>
internal sealed class CountingAdditionalText(string path, string text) : AdditionalText
{
	private readonly SourceText _text = SourceText.From(text);
	private int _reads;

	/// <inheritdoc />
	public override string Path { get; } = path;

	/// <summary>
	/// Gets how many times the content was asked for.
	/// </summary>
	public int Reads => _reads;

	/// <inheritdoc />
	public override SourceText GetText(CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _reads);

		return _text;
	}
}
