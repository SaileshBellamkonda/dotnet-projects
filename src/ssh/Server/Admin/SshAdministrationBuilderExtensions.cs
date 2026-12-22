// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// The verbs of server administration.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAdministrationBuilderExtensions
{
	/// <summary>Adds <see cref="ISshServerAdministration"/> to the server.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes its settings, or <see langword="null"/> to keep the defaults.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAdministration(this ISshServerBuilder builder, string owner, Action<SshServerAdministrationOptions>? configure = null) => throw new NotImplementedException();

	/// <summary>Selects who may carry out which administration action.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="authorizer">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAdministrationAuthorizer(this ISshServerBuilder builder, string owner, ISshAdministrationAuthorizer authorizer) => throw new NotImplementedException();

	/// <summary>Selects who may carry out which administration action, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseAdministrationAuthorizer(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAdministrationAuthorizer> factory) => throw new NotImplementedException();

	/// <summary>Selects who may watch which session.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="policy">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseSessionWatchPolicy(this ISshServerBuilder builder, string owner, ISshSessionWatchPolicy policy) => throw new NotImplementedException();

	/// <summary>Selects who may watch which session, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseSessionWatchPolicy(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshSessionWatchPolicy> factory) => throw new NotImplementedException();

	/// <summary>Adds a transport that makes administration reachable from outside the process.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="transport">What is added.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAdministrationTransport(this ISshServerBuilder builder, string owner, string name, ISshAdministrationTransport transport) => throw new NotImplementedException();

	/// <summary>Adds an administration transport made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddAdministrationTransport(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshAdministrationTransport> factory) => throw new NotImplementedException();
}
