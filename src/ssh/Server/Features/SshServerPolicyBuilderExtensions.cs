// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The verbs of path policy, approval, key use and the terminal handler.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshServerPolicyBuilderExtensions
{
	/// <summary>Adds a path policy.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="policy">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddPathPolicy(this ISshServerBuilder builder, string owner, string name, ISshPathPolicy policy) => throw new NotImplementedException();

	/// <summary>Adds a path policy that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddPathPolicy(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshPathPolicy> factory) => throw new NotImplementedException();

	/// <summary>Removes a path policy.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemovePathPolicy(this ISshServerBuilder builder, string owner, string name) => throw new NotImplementedException();

	/// <summary>Selects what approves held requests.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="approver">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseApprover(this ISshServerBuilder builder, string owner, ISshApprover approver) => throw new NotImplementedException();

	/// <summary>Selects what approves held requests, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseApprover(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshApprover> factory) => throw new NotImplementedException();

	/// <summary>Selects what records the use of keys.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="recorder">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseKeyUseRecorder(this ISshServerBuilder builder, string owner, ISshKeyUseRecorder recorder) => throw new NotImplementedException();

	/// <summary>Selects what records the use of keys, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseKeyUseRecorder(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshKeyUseRecorder> factory) => throw new NotImplementedException();

	/// <summary>Installs the built-in terminal handler for shells and commands.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that installs it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseTerminalHandler(this ISshServerBuilder builder, string owner, Action<SshTerminalOptions>? configure = null) => throw new NotImplementedException();
}
