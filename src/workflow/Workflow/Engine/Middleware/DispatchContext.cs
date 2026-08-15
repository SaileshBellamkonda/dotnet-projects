// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Middleware;

/// <summary>
/// A property bag shared between the middleware components of one <see cref="DispatchPipeline"/> run.
/// </summary>
/// <remarks>
/// Consumed by <c>Workflow</c>'s own <c>IWorkflowWorkerBuilder</c> middleware delegates.
/// </remarks>
public sealed class DispatchContext
{
	private readonly Dictionary<string, object?> _properties = new(StringComparer.Ordinal);

	/// <summary>Sets a property, keyed by <typeparamref name="T"/>'s full type name.</summary>
	/// <typeparam name="T">The property's type.</typeparam>
	/// <param name="value">The property's value.</param>
	public void SetProperty<T>(T value) => SetProperty(typeof(T).FullName!, value);

	/// <summary>Sets a named property.</summary>
	/// <typeparam name="T">The property's type.</typeparam>
	/// <param name="key">The property's key.</param>
	/// <param name="value">The property's value.</param>
	public void SetProperty<T>(string key, T value) => _properties[key] = value;

	/// <summary>Gets a property, keyed by <typeparamref name="T"/>'s full type name.</summary>
	/// <typeparam name="T">The property's type.</typeparam>
	/// <returns>The property's value, or <see langword="default"/> if it was never set.</returns>
	public T? GetProperty<T>() => GetProperty<T>(typeof(T).FullName!);

	/// <summary>Gets a named property.</summary>
	/// <typeparam name="T">The property's type.</typeparam>
	/// <param name="key">The property's key.</param>
	/// <returns>The property's value, or <see langword="default"/> if it was never set.</returns>
	public T? GetProperty<T>(string key) => _properties.TryGetValue(key, out object? value) ? (T?)value : default;
}
