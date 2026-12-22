// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The base of the builders that features are added, removed and changed on.
/// </summary>
/// <remarks>
/// <para>
/// A verb is an extension method on a builder. It checks its arguments first, records what it does in the feature log
/// and registers what the item needs. A package writes verbs of its own with <see cref="SshFeatureOperations"/>, the
/// same way the libraries do.
/// </para>
/// <para>
/// Builders are for set-up only: they are not thread-safe, and a verb called after the container is built throws.
/// </para>
/// <para>
/// What a verb registers is a service of the public contract of the item, such as <see cref="ISshAuditSink"/>. For a
/// named builder it is a keyed service with the name as its key.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshFeatureBuilder
{
	/// <summary>Gets the services of the container.</summary>
	/// <value>The collection the verbs register in.</value>
	IServiceCollection Services { get; }

	/// <summary>Gets the name of the client or server that is set up.</summary>
	/// <value><see langword="null"/> for the unnamed one. It is the service key of its registry.</value>
	string? Name { get; }
}
