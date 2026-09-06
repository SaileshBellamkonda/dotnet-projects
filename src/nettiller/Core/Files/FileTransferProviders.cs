// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Finds the <see cref="IFileTransferProvider"/> of an open session among the capability providers that the transport packages registered.
/// </summary>
internal static class FileTransferProviders
{
	/// <summary>Asks the providers, in registration order, for the file channel of a session.</summary>
	/// <param name="providers">The registered providers.</param>
	/// <param name="session">The open session whose connection carries the channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the first provider that offers a file channel for the session.</returns>
	/// <exception cref="DeviceUnsupportedException">No provider offers a file channel for the transport of the session.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal static async ValueTask<IFileTransferProvider> ResolveAsync(IEnumerable<IDeviceCapabilityProvider<IFileTransferProvider>> providers, DeviceSession session, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);

		return await ResolveAsync(providers, new SessionCapabilityContext(session), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Asks the providers, in registration order, for the file channel of a connection that has no session.</summary>
	/// <param name="providers">The registered providers.</param>
	/// <param name="connection">The connection that carries the channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the first provider that offers a file channel for the connection.</returns>
	/// <exception cref="DeviceUnsupportedException">No provider offers a file channel for the transport of the connection.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal static async ValueTask<IFileTransferProvider> ResolveAsync(IEnumerable<IDeviceCapabilityProvider<IFileTransferProvider>> providers, DeviceFileConnection connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		return await ResolveAsync(providers, new TransportCapabilityContext(connection.DeviceType, connection.Protocol, connection.Transport), cancellationToken).ConfigureAwait(false);
	}

	private static async ValueTask<IFileTransferProvider> ResolveAsync(IEnumerable<IDeviceCapabilityProvider<IFileTransferProvider>> providers, DeviceCapabilityContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(providers);

		foreach (IDeviceCapabilityProvider<IFileTransferProvider> candidate in providers)
		{
			IFileTransferProvider? provider = await candidate.TryProvideAsync(context, cancellationToken).ConfigureAwait(false);
			if (provider is not null)
			{
				return provider;
			}
		}

		throw new DeviceUnsupportedException("The connection to this device offers no file channel. Select a protocol that provides one with the matching Use...Protocol verb.");
	}
}
