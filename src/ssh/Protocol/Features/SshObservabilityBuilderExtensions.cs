// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of session recording.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshObservabilityBuilderExtensions
{
	/// <summary>Selects the session recorder, which turns recording on.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="recorder">The recorder.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshObservabilityBuilder UseSessionRecorder(this ISshObservabilityBuilder scope, string owner, ISshSessionRecorder recorder)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Use(scope, owner, SshFeatureSeams.SESSION_RECORDER, recorder);

		return scope;
	}

	/// <summary>Selects a session recorder that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshObservabilityBuilder UseSessionRecorder(this ISshObservabilityBuilder scope, string owner, string name, Func<IServiceProvider, ISshSessionRecorder> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.UseFactory(scope, owner, SshFeatureSeams.SESSION_RECORDER, name, factory);

		return scope;
	}

	/// <summary>Adds a filter of the text of a peer that is logged, on top of the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the filter.</param>
	/// <param name="filter">The filter.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	/// <remarks>
	/// <para>
	/// The filter belongs to the side of the builder: a client and a server of one name each take only their own. Added
	/// for both sides, it serves both.
	/// </para>
	/// </remarks>
	public static ISshObservabilityBuilder AddPeerTextFilter(this ISshObservabilityBuilder scope, string owner, string name, ISshPeerTextFilter filter)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		SshVerbs.Add(scope, owner, SshFeatureSeams.PEER_TEXT_FILTER, name, filter);

		return scope;
	}

	/// <summary>Adds a filter of peer text that needs services of the host, on top of the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the filter.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshObservabilityBuilder AddPeerTextFilter(this ISshObservabilityBuilder scope, string owner, string name, Func<IServiceProvider, ISshPeerTextFilter> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.PEER_TEXT_FILTER, name, factory, null);

		return scope;
	}

	/// <summary>Removes a filter of peer text.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key of the filter.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshObservabilityBuilder RemovePeerTextFilter(this ISshObservabilityBuilder scope, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.PEER_TEXT_FILTER, name);

		return scope;
	}
}
