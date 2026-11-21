// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// A parser double that finds no template for any call. NetTiller creates it through the container, so it has a public constructor.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container of the test creates it as the output parser of NetTiller.")]
internal sealed class NotFoundCliOutputParser : ICliOutputParser
{
	/// <inheritdoc/>
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
		new(ParseStatus.TemplateNotFound, []);
}
