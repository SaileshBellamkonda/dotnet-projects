// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Generators;

/// <summary>
/// The source of one context, without the tags of the program, and the errors found in it.
/// </summary>
internal sealed record ContextModel(string HintName, string Header, string Body, string Footer, EquatableArray<DiagnosticModel> Diagnostics);
