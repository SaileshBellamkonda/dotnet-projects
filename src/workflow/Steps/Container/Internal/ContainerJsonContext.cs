// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>The JSON of what names a run.</summary>
[JsonSerializable(typeof(string[]))]
internal sealed partial class ContainerJsonContext : JsonSerializerContext;
