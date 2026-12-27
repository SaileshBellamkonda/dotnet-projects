// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The input of <c>Transform/Template</c>.</summary>
/// <param name="Template">Text with <c>{{ expression }}</c> placeholders, each a JMESPath expression over <paramref name="Data"/>. There are no loops or code.</param>
/// <param name="Data">The value the expressions read.</param>
/// <param name="Escaping">How the inserted values are escaped.</param>
public sealed record TransformTemplateRequestV1(string Template, JsonNode Data, TemplateEscaping Escaping = TemplateEscaping.None) : BaseInput;
