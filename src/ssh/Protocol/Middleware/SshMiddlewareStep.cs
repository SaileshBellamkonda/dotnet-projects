// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>
/// One middleware of a composed pipeline.
/// </summary>
/// <typeparam name="TContext">What is known of the request.</typeparam>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshMiddlewareStep<TContext>
{
	/// <summary>Initializes a step.</summary>
	/// <param name="name">The audit name of the middleware.</param>
	/// <param name="invoke">Calls the middleware.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <see langword="null"/> or blank.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="invoke"/> is <see langword="null"/>.</exception>
	public SshMiddlewareStep(string name, Func<TContext, SshMiddlewareNext<TContext>, CancellationToken, ValueTask> invoke)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(invoke);
		Name = name;
		Invoke = invoke;
	}

	/// <summary>Gets the audit name of the middleware.</summary>
	/// <value>What a refusal is recorded with.</value>
	public string Name { get; }

	/// <summary>Gets what calls the middleware.</summary>
	/// <value>Given the context, the rest of the pipeline and a token that is cancelled when the request is given up.</value>
	public Func<TContext, SshMiddlewareNext<TContext>, CancellationToken, ValueTask> Invoke { get; }
}
