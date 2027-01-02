// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>What reading a document gave.</summary>
/// <param name="Document">The document, or <see langword="null"/> when it has problems.</param>
/// <param name="Problems">All problems found, empty when the document was read.</param>
internal sealed record DefinitionParseResult(DefinitionDocument? Document, IReadOnlyList<DefinitionProblem> Problems);
