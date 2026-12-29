// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The verbs of path policy, approval and key use.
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
	public static ISshServerBuilder AddPathPolicy(this ISshServerBuilder builder, string owner, string name, ISshPathPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Add(builder, owner, SshServerPolicyFeatureSeams.PATH_POLICY, name, policy);
	}

	/// <summary>Adds a path policy that needs services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key it is added under.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder AddPathPolicy(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshPathPolicy> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.AddFactory(builder, owner, SshServerPolicyFeatureSeams.PATH_POLICY, name, factory);
	}

	/// <summary>Removes a path policy.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key it was added under.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder RemovePathPolicy(this ISshServerBuilder builder, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Remove(builder, owner, SshServerPolicyFeatureSeams.PATH_POLICY, name);
	}

	/// <summary>Selects what approves held requests.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="approver">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseApprover(this ISshServerBuilder builder, string owner, ISshApprover approver)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerPolicyFeatureSeams.APPROVER, approver);
	}

	/// <summary>Selects what approves held requests, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseApprover(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshApprover> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerPolicyFeatureSeams.APPROVER, name, factory);
	}

	/// <summary>Selects what masks the secrets of a command line before it is stored.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="redactor">The redactor; see <see cref="ISshCommandRedactor"/> for where it is applied.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseCommandRedactor(this ISshServerBuilder builder, string owner, ISshCommandRedactor redactor)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerPolicyFeatureSeams.COMMAND_REDACTOR, redactor);
	}

	/// <summary>Selects what masks the secrets of a command line, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseCommandRedactor(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshCommandRedactor> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerPolicyFeatureSeams.COMMAND_REDACTOR, name, factory);
	}

	/// <summary>Selects what records the use of keys.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="recorder">What is selected.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseKeyUseRecorder(this ISshServerBuilder builder, string owner, ISshKeyUseRecorder recorder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.Use(builder, owner, SshServerPolicyFeatureSeams.KEY_USE_RECORDER, recorder);
	}

	/// <summary>Selects what records the use of keys, made with services of the host.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package that selects it.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">Makes it, once for the container.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshServerBuilder UseKeyUseRecorder(this ISshServerBuilder builder, string owner, string name, Func<IServiceProvider, ISshKeyUseRecorder> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshServerVerbs.UseFactory(builder, owner, SshServerPolicyFeatureSeams.KEY_USE_RECORDER, name, factory);
	}
}
