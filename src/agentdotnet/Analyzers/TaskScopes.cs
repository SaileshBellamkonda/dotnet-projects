// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Matches <c>TaskScope</c> of the Concurrency package by name.
/// </summary>
internal static class TaskScopes
{
	/// <summary>
	/// Says whether a type is <c>TaskScope</c>.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <returns><see langword="true"/> when the type is <c>TaskScope</c>.</returns>
	public static bool IsScope(ITypeSymbol? type) => TypeNames.Is(type, "GoldBull.AgentDotNet.Concurrency", "TaskScope");

	/// <summary>
	/// Says whether an operation is a call of <c>TaskScope.Start</c>.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <returns><see langword="true"/> when the operation starts a task of a scope.</returns>
	public static bool IsStart(IOperation? operation)
		=> operation is IInvocationOperation { TargetMethod: { Name: "Start", ContainingType: var type } } && IsScope(type);
}
