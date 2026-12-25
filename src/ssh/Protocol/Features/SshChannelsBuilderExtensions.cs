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
	public static ISshChannelsBuilder AddSubsystem(this ISshChannelsBuilder scope, string owner, ISshSubsystem subsystem)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(subsystem);
		SshVerbs.Add(scope, owner, SshFeatureSeams.SUBSYSTEM, subsystem.Name, subsystem, subsystem.Name);

		return scope;
	}

	/// <summary>Removes a subsystem.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the subsystem.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveSubsystem(this ISshChannelsBuilder scope, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.SUBSYSTEM, name);

		return scope;
	}

	/// <summary>Adds a subsystem that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the item, which the one made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddSubsystem(this ISshChannelsBuilder scope, string owner, string name, Func<IServiceProvider, ISshSubsystem> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.SUBSYSTEM, name, factory, static item => item.Name, name);

		return scope;
	}

	/// <summary>Adds the handler of a channel type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="handler">The handler; the key is its channel type.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddChannelHandler(this ISshChannelsBuilder scope, string owner, ISshChannelHandler handler)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(handler);
		SshVerbs.Add(scope, owner, SshFeatureSeams.CHANNEL_HANDLER, handler.ChannelType, handler, handler.ChannelType);

		return scope;
	}

	/// <summary>Adds a channel handler that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="channelType">The channel type the handler made must serve.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddChannelHandler(this ISshChannelsBuilder scope, string owner, string channelType, Func<IServiceProvider, ISshChannelHandler> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.CHANNEL_HANDLER, channelType, factory, static item => item.ChannelType, channelType);

		return scope;
	}

	/// <summary>Removes the handler of a channel type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="channelType">The channel type.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveChannelHandler(this ISshChannelsBuilder scope, string owner, string channelType)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.CHANNEL_HANDLER, channelType);

		return scope;
	}

	/// <summary>Adds the handler of a global request.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="handler">The handler; the key is its request name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddGlobalRequestHandler(this ISshChannelsBuilder scope, string owner, ISshGlobalRequestHandler handler)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(handler);
		SshVerbs.Add(scope, owner, SshFeatureSeams.GLOBAL_REQUEST_HANDLER, handler.RequestName, handler, handler.RequestName);

		return scope;
	}

	/// <summary>Adds a global request handler that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="requestName">The request name the handler made must serve.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddGlobalRequestHandler(this ISshChannelsBuilder scope, string owner, string requestName, Func<IServiceProvider, ISshGlobalRequestHandler> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.GLOBAL_REQUEST_HANDLER, requestName, factory, static item => item.RequestName, requestName);

		return scope;
	}

	/// <summary>Removes the handler of a global request.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="requestName">The request name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveGlobalRequestHandler(this ISshChannelsBuilder scope, string owner, string requestName)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.GLOBAL_REQUEST_HANDLER, requestName);

		return scope;
	}

	/// <summary>Adds the handler of a request on channels of one type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="handler">The handler; the key is its channel type and request name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddChannelRequestHandler(this ISshChannelsBuilder scope, string owner, ISshChannelRequestHandler handler)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(handler);
		SshVerbs.Add(scope, owner, SshFeatureSeams.CHANNEL_REQUEST_HANDLER, $"{handler.ChannelType}/{handler.RequestName}", handler, handler.ChannelType, handler.RequestName);

		return scope;
	}

	/// <summary>Adds a channel request handler that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="channelType">The channel type the handler made must serve.</param>
	/// <param name="requestName">The request name it must serve.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder AddChannelRequestHandler(this ISshChannelsBuilder scope, string owner, string channelType, string requestName, Func<IServiceProvider, ISshChannelRequestHandler> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(channelType);
		ArgumentException.ThrowIfNullOrWhiteSpace(requestName);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.CHANNEL_REQUEST_HANDLER, $"{channelType}/{requestName}", factory, static item => $"{item.ChannelType}/{item.RequestName}", channelType, requestName);

		return scope;
	}

	/// <summary>Removes the handler of a request on channels of one type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="channelType">The channel type.</param>
	/// <param name="requestName">The request name.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshChannelsBuilder RemoveChannelRequestHandler(this ISshChannelsBuilder scope, string owner, string channelType, string requestName)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(channelType);
		ArgumentException.ThrowIfNullOrWhiteSpace(requestName);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.CHANNEL_REQUEST_HANDLER, $"{channelType}/{requestName}");

		return scope;
	}
}
