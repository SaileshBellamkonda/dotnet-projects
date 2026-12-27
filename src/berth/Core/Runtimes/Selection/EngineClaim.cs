#nullable enable

using System;

namespace GoldBull.Berth.Runtimes.Selection;

/// <summary>
/// Holds the one engine whose containers use a resource with contents.
/// </summary>
internal sealed class EngineClaim
{
	private string? _runtime;

	/// <summary>
	/// Records the runtime of a container that uses the resource.
	/// </summary>
	/// <param name="resource">The name of the resource, for the message.</param>
	/// <param name="runtime">The name of the runtime.</param>
	/// <exception cref="InvalidOperationException">Thrown when a container of another runtime uses the resource.</exception>
	public void Claim(string resource, string runtime)
	{
		if (_runtime is not null && _runtime != runtime)
		{
			throw new InvalidOperationException($"The volume '{resource}' is used on the '{_runtime}' runtime and cannot also be used on '{runtime}': each engine has its own volumes.");
		}

		_runtime = runtime;
	}

	/// <summary>
	/// Forgets the runtime, once the resource is gone.
	/// </summary>
	public void Release() => _runtime = null;
}
