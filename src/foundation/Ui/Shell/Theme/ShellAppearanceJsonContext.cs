// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.Ui.Shell.Theme;

/// <summary>
/// The JSON form of an appearance, which the script of the document writes as well.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ShellAppearance))]
internal sealed partial class ShellAppearanceJsonContext : JsonSerializerContext;
