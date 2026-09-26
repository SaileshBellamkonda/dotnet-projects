// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.LanguageServer;

/// <summary>
/// The source-generated serialization of the messages of the language server: camel-case names, and a member without a value is
/// left out unless the message says otherwise.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LspNotification))]
[JsonSerializable(typeof(LspInitializeResponse))]
[JsonSerializable(typeof(LspShutdownResponse))]
[JsonSerializable(typeof(LspErrorResponse))]
[JsonSerializable(typeof(LspDocumentParams))]
internal sealed partial class LspJsonContext : JsonSerializerContext;
