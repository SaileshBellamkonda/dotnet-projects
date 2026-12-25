// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Attributes;

/// <summary>
/// Marks a property or parameter of a step or workflow input or result as a secret value.
/// </summary>
/// <remarks>
/// The mark is for the published schema, which tells a reader of the catalogue that the member holds a secret. It
/// removes nothing from history: the value is stored and logged as any other value is. To keep a secret out of
/// history, pass the name of a connection or of a secret instead of its value.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class SecretValueAttribute : Attribute;
