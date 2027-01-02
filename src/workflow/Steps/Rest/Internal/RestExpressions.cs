// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>The JMESPath engine of the definitions, without functions a host adds, so that a document means the same everywhere.</summary>
internal static class RestExpressions
{
	internal static JmesPathEngine Engine { get; } = new(options: new JmesPathOptions { MaxWork = 1_000_000 });

	internal static bool IsValid(string expression) => Engine.TryParse(expression, out _, out _);
}
