// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.CodeTools;

/// <summary>
/// An <see cref="AdditionalText"/> that lives in memory, so tests can hand translation files to the generator.
/// </summary>
/// <param name="path">The path the generator sees.</param>
/// <param name="text">The file content.</param>
internal sealed class InMemoryAdditionalText(string path, string text) : AdditionalText
{
	private readonly SourceText _text = SourceText.From(text);

	/// <inheritdoc />
	public override string Path { get; } = path;

	/// <inheritdoc />
	public override SourceText GetText(CancellationToken cancellationToken = default) => _text;
}
