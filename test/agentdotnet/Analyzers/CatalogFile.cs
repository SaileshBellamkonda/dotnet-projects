// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// An additional file held in memory.
/// </summary>
/// <param name="path">The path of the file.</param>
/// <param name="content">The text of the file.</param>
internal sealed class CatalogFile(string path, string content) : AdditionalText
{
	/// <summary>
	/// Gets the path of the file.
	/// </summary>
	/// <value>The path.</value>
	public override string Path { get; } = path;

	/// <summary>
	/// Gets the text of the file.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that is not needed.</param>
	/// <returns>The text.</returns>
	public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content);
}
