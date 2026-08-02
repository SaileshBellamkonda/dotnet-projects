// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Cli.Internal;

/// <summary>
/// Adapts an <see cref="IHost"/> service provider to Spectre.Console's <see cref="ITypeResolver"/> contract.
/// </summary>
/// <remarks>
/// <para>
/// Spectre.Console uses <see cref="ITypeResolver"/> to construct command instances. This implementation
/// delegates resolution to <see cref="IServiceProvider.GetService"/> on the hosted DI container,
/// returning <see langword="null"/> for unregistered types.
/// </para>
/// <para>
/// The underlying <see cref="IHost"/> is disposed when this resolver is disposed.
/// </para>
/// </remarks>
/// <param name="host">The <see cref="IHost"/> whose service provider will be used for type resolution. Must not be <see langword="null"/>.</param>
internal sealed class HostTypeResolver(IHost host) : ITypeResolver, IDisposable
{
	/// <summary>
	/// The underlying <see cref="IHost"/> whose service provider is used for type resolution.
	/// </summary>
	private readonly IHost _host = host ?? throw new ArgumentNullException(nameof(host));

	/// <summary>
	/// <see langword="true"/> once <see cref="Dispose()"/> has been called.
	/// </summary>
	private bool _disposedValue;

	/// <summary>
	/// Resolves a service of the specified type from the hosted DI container.
	/// </summary>
	/// <param name="type">The type to resolve, or <see langword="null"/>.</param>
	/// <returns>The resolved service instance, or <see langword="null"/> if <paramref name="type"/> is <see langword="null"/> or not registered.</returns>
	public object? Resolve(Type? type)
	{
		if (type is null)
		{
			return null;
		}
		return _host.Services.GetService(type);
	}

	/// <summary>Core disposal logic: disposes the underlying <see cref="IHost"/> when called with <paramref name="disposing"/> set to <see langword="true"/>.</summary>
	/// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>; <see langword="false"/> when called from the finalizer.</param>
	private void Dispose(bool disposing)
	{
		if (!_disposedValue)
		{
			if (disposing)
			{
				_host.Dispose();
			}

			_disposedValue = true;
		}
	}

	/// <summary>Disposes the <see cref="IHost"/> and suppresses finalization.</summary>
	public void Dispose()
	{
		// Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}
}
