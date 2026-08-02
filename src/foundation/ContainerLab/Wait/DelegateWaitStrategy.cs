// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Readiness check that wraps an arbitrary caller-supplied delegate as an <see cref="IContainerLabWaitStrategy"/>.
/// </summary>
/// <remarks>
/// <para>
/// For a readiness condition this library does not anticipate — a custom application-level handshake, an HTTP health endpoint, a check spanning more than one
/// node — a caller supplies the probe itself instead of implementing <see cref="IContainerLabWaitStrategy"/> directly.
/// </para>
/// </remarks>
/// <seealso cref="IContainerLabWaitStrategy"/>
public sealed class DelegateWaitStrategy : IContainerLabWaitStrategy
{
	private readonly Func<ContainerLabNodeEndpoint, CancellationToken, Task<bool>> _probe;

	/// <summary>
	/// Initializes a new instance of the <see cref="DelegateWaitStrategy"/> class.
	/// </summary>
	/// <param name="probe">The delegate invoked by <see cref="IsReadyAsync"/> for every probe attempt.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="probe"/> is <see langword="null"/>.</exception>
	public DelegateWaitStrategy(Func<ContainerLabNodeEndpoint, CancellationToken, Task<bool>> probe)
	{
		ArgumentNullException.ThrowIfNull(probe);
		_probe = probe;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Calls through to the delegate supplied at construction with no additional behavior: whatever that delegate returns or throws is exactly what this method
	/// returns or throws.
	/// </para>
	/// </remarks>
	public Task<bool> IsReadyAsync(ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(endpoint);
		return _probe(endpoint, cancellationToken);
	}
}
