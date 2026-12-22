// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of channel types, requests and subsystems.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.5.
/// </para>
/// </remarks>
public static class SshChannelsBuilderExtensions
{
	/// <summary>Adds a subsystem.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="subsystem">The subsystem.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshChannelsBuilder AddSubsystem(this ISshChannelsBuilder scope, string owner, ISshSubsystem subsystem) => throw new NotImplementedException();

	/// <summary>Removes a subsystem.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the subsystem.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveSubsystem(this ISshChannelsBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Adds a subsystem that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the item, which the one made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddSubsystem(this ISshChannelsBuilder scope, string owner, string name, Func<IServiceProvider, ISshSubsystem> factory) => throw new NotImplementedException();

	/// <summary>Adds the handler of a channel type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="handler">The handler; the key is its channel type.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddChannelHandler(this ISshChannelsBuilder scope, string owner, ISshChannelHandler handler) => throw new NotImplementedException();

	/// <summary>Adds a channel handler that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="channelType">The channel type the handler made must serve.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddChannelHandler(this ISshChannelsBuilder scope, string owner, string channelType, Func<IServiceProvider, ISshChannelHandler> factory) => throw new NotImplementedException();

	/// <summary>Removes the handler of a channel type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="channelType">The channel type.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveChannelHandler(this ISshChannelsBuilder scope, string owner, string channelType) => throw new NotImplementedException();

	/// <summary>Adds the handler of a global request.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="handler">The handler; the key is its request name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddGlobalRequestHandler(this ISshChannelsBuilder scope, string owner, ISshGlobalRequestHandler handler) => throw new NotImplementedException();

	/// <summary>Adds a global request handler that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="requestName">The request name the handler made must serve.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddGlobalRequestHandler(this ISshChannelsBuilder scope, string owner, string requestName, Func<IServiceProvider, ISshGlobalRequestHandler> factory) => throw new NotImplementedException();

	/// <summary>Removes the handler of a global request.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="requestName">The request name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveGlobalRequestHandler(this ISshChannelsBuilder scope, string owner, string requestName) => throw new NotImplementedException();

	/// <summary>Adds the handler of a request on channels of one type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="handler">The handler; the key is its channel type and request name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddChannelRequestHandler(this ISshChannelsBuilder scope, string owner, ISshChannelRequestHandler handler) => throw new NotImplementedException();

	/// <summary>Adds a channel request handler that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="channelType">The channel type the handler made must serve.</param>
	/// <param name="requestName">The request name it must serve.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddChannelRequestHandler(this ISshChannelsBuilder scope, string owner, string channelType, string requestName, Func<IServiceProvider, ISshChannelRequestHandler> factory) => throw new NotImplementedException();

	/// <summary>Removes the handler of a request on channels of one type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="channelType">The channel type.</param>
	/// <param name="requestName">The request name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveChannelRequestHandler(this ISshChannelsBuilder scope, string owner, string channelType, string requestName) => throw new NotImplementedException();
}
