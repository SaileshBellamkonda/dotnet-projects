// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// One call of a parser for a contract scenario: the arguments of <see cref="IStructuredOutputParser.TryParse"/>.
/// </summary>
/// <param name="Platform">The template platform name.</param>
/// <param name="Command">The command whose output is parsed.</param>
/// <param name="RawOutput">The output.</param>
/// <param name="Hostname">The device host name, or <see langword="null"/>.</param>
/// <param name="TemplateName">An explicit template name, or <see langword="null"/>.</param>
public sealed record StructuredParserContractSample(string Platform, string Command, string RawOutput, string? Hostname = null, string? TemplateName = null);
