// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.Lode.Generators;

/// <summary>
/// A diagnostic of the generator in a form that the incremental driver can compare.
/// </summary>
internal sealed record DiagnosticModel(string Id, string Argument, string Path, TextSpan Span, LinePositionSpan Lines)
{
#pragma warning disable IDE0090 // The release tracking analyzer (RS2002) finds a descriptor only by its type name.
	private static readonly DiagnosticDescriptor _unsupported = new DiagnosticDescriptor(
		"GBLD0701", "Type is not supported", "type {0} is not supported", "GoldBull.Lode", DiagnosticSeverity.Error, isEnabledByDefault: true);

	private static readonly DiagnosticDescriptor _registry = new DiagnosticDescriptor(
		"GBLD0702", "Invalid registry", "invalid registry: {0}", "GoldBull.Lode", DiagnosticSeverity.Error, isEnabledByDefault: true);
#pragma warning restore IDE0090

	public static DiagnosticModel Create(string id, string argument, Location? location)
		=> new(id, argument, location?.SourceTree?.FilePath ?? string.Empty, location?.SourceSpan ?? default, location?.GetLineSpan().Span ?? default);

	public Diagnostic ToDiagnostic(Compilation compilation)
	{
		// The location in the tree itself keeps the pragma and editorconfig behaviour of a source diagnostic.
		SyntaxTree? tree = compilation.SyntaxTrees.FirstOrDefault(t => t.FilePath == Path && t.Length >= Span.End);
		Location location = tree is null ? Location.Create(Path, Span, Lines) : Location.Create(tree, Span);
		return Diagnostic.Create(Id == "GBLD0701" ? _unsupported : _registry, location, Argument);
	}
}
