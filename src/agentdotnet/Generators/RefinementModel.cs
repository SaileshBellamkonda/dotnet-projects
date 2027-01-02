// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.AgentDotNet.Generators;

/// <summary>
/// What the source of one refinement type is written from. It holds text only, so that two runs over an unchanged type
/// compare equal.
/// </summary>
/// <param name="HintName">The name of the generated file.</param>
/// <param name="Namespace">The namespace, empty for the global one.</param>
/// <param name="Containers">The declarations of the containing types, outermost first, one per line.</param>
/// <param name="Declaration">The declaration of the type, such as <c>partial record struct Name</c>.</param>
/// <param name="TypeName">The name of the type without type arguments.</param>
/// <param name="TypeReference">The name of the type with its type parameters.</param>
/// <param name="ValueType">The fully qualified type of the value.</param>
/// <param name="Predicate">The name of the predicate method.</param>
/// <param name="ValueGenerator">The CsCheck generator of the value type, or <see langword="null"/> when CsCheck has none.</param>
internal sealed record RefinementModel(
	string HintName,
	string Namespace,
	string Containers,
	string Declaration,
	string TypeName,
	string TypeReference,
	string ValueType,
	string Predicate,
	string? ValueGenerator);

/// <summary>
/// A position in a source file, held by value so that it can be cached.
/// </summary>
/// <param name="Path">The path of the file.</param>
/// <param name="Span">The span in the text.</param>
/// <param name="Lines">The span in lines and characters.</param>
internal sealed record Position(string Path, TextSpan Span, LinePositionSpan Lines);

/// <summary>
/// The outcome for one marked type: a model to generate from, or the reason why nothing can be generated.
/// </summary>
/// <param name="Model">The model, or <see langword="null"/> when the type cannot be generated.</param>
/// <param name="TypeName">The name of the marked type.</param>
/// <param name="Problem">Why the type cannot be generated, or <see langword="null"/>.</param>
/// <param name="Position">Where the type is declared, or <see langword="null"/> when there is no problem.</param>
internal sealed record RefinementResult(RefinementModel? Model, string TypeName, string? Problem, Position? Position);
