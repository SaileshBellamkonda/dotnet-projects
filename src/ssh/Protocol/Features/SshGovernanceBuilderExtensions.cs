// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of audit.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshGovernanceBuilderExtensions
{
	/// <summary>Adds an audit sink beside the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the sink.</param>
	/// <param name="sink">The sink.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshGovernanceBuilder AddAuditSink(this ISshGovernanceBuilder scope, string owner, string name, ISshAuditSink sink)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		SshVerbs.Add(scope, owner, SshFeatureSeams.AUDIT_SINK, name, sink);

		return scope;
	}

	/// <summary>Removes an audit sink, which is then not called.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The key of the sink.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshGovernanceBuilder RemoveAuditSink(this ISshGovernanceBuilder scope, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.Remove(scope, owner, SshFeatureSeams.AUDIT_SINK, name);

		return scope;
	}

	/// <summary>Adds an audit sink that needs services of the host.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The key of the sink.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshGovernanceBuilder AddAuditSink(this ISshGovernanceBuilder scope, string owner, string name, Func<IServiceProvider, ISshAuditSink> factory)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshVerbs.AddFactory(scope, owner, SshFeatureSeams.AUDIT_SINK, name, factory, null);

		return scope;
	}
}
