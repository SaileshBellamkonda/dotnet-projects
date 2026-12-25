#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Knows the runtimes by name, and which one the environment asks for.
/// </summary>
internal sealed class RuntimeRegistry
{
	/// <summary>
	/// The environment variable that names the runtime for every Linux container.
	/// </summary>
	public const string OverrideVariable = "BERTH_RUNTIME";

	private readonly Dictionary<string, Func<ICliRunner, IContainerRuntime>> _factories = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Initializes a new instance of the <see cref="RuntimeRegistry" /> class.
	/// </summary>
	/// <param name="registrations">The name and the factory of each runtime.</param>
	/// <exception cref="ArgumentException">Two runtimes have the same name.</exception>
	public RuntimeRegistry(params (string Name, Func<ICliRunner, IContainerRuntime> Factory)[] registrations)
	{
		foreach ((string name, Func<ICliRunner, IContainerRuntime> factory) in registrations)
		{
			_factories.Add(name, factory);
		}
	}

	/// <summary>
	/// Gets the registry of the runtimes the library ships.
	/// </summary>
	/// <value>The registry. Each runtime adds its registration here.</value>
	public static RuntimeRegistry Default { get; } = new(
		(DockerRuntime.RuntimeName, static runner => DockerEngineEnvironment.CreateRuntime(runner)));

	/// <summary>
	/// Returns a value indicating whether a runtime is registered.
	/// </summary>
	/// <param name="name">The name of the runtime, compared without case.</param>
	/// <returns><see langword="true"/> when the registry can create the runtime.</returns>
	public bool Contains(string name) => _factories.ContainsKey(name);

	/// <summary>
	/// Creates a runtime.
	/// </summary>
	/// <param name="name">The name of the runtime, compared without case.</param>
	/// <param name="runner">The runner the runtime starts commands with.</param>
	/// <returns>The new runtime.</returns>
	/// <exception cref="ArgumentException">Thrown when no runtime has the name.</exception>
	public IContainerRuntime Create(string name, ICliRunner runner)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentNullException.ThrowIfNull(runner);

		return _factories.TryGetValue(name, out Func<ICliRunner, IContainerRuntime>? factory)
			? factory(runner)
			: throw new ArgumentException($"Unknown runtime '{name}'. Registered runtimes: {KnownNames()}.", nameof(name));
	}

	/// <summary>
	/// Creates the runtime that <see cref="OverrideVariable" /> names for Linux containers.
	/// </summary>
	/// <param name="runner">The runner the runtime starts its commands with.</param>
	/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
	/// <returns>The runtime, or <see langword="null" /> when the variable is unset or blank.</returns>
	/// <exception cref="InvalidOperationException">The variable names a runtime that is not registered.</exception>
	public IContainerRuntime? CreateOverride(ICliRunner runner, Func<string, string?> getEnvironmentVariable)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

		string? name = getEnvironmentVariable(OverrideVariable)?.Trim();

		if (string.IsNullOrEmpty(name))
		{
			return null;
		}

		if (_factories.TryGetValue(name, out Func<ICliRunner, IContainerRuntime>? factory))
		{
			return factory(runner);
		}

		throw new InvalidOperationException($"{OverrideVariable} names the unknown runtime '{name}'. Registered runtimes: {KnownNames()}.");
	}

	private string KnownNames() => _factories.Count == 0 ? "none" : string.Join(", ", _factories.Keys.Order(StringComparer.Ordinal));
}
