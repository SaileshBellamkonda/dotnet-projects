// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>
/// One block of a pipeline builder: a context type and the names of the middleware placed in it.
/// </summary>
/// <param name="context">The context type of the block.</param>
/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshMiddlewareBlockPlacement(SshMiddlewareContextType context)
{
	private readonly List<string> _names = [];

	/// <summary>Gets the context type of the block.</summary>
	/// <value>The block applies to it and to the types that derive from it.</value>
	public SshMiddlewareContextType Context { get; } = context ?? throw new ArgumentNullException(nameof(context));

	/// <summary>Gets the names placed, in order.</summary>
	/// <value>The audit names of the middleware.</value>
	public IReadOnlyList<string> Names => _names;

	/// <summary>Places a middleware next.</summary>
	/// <param name="name">Its audit name.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <see langword="null"/> or blank.</exception>
	public void Add(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		_names.Add(name);
	}
}
