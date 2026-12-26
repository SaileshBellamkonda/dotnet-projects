// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Gives the programs of a session the address of the agent that was forwarded to it.
/// </summary>
/// <remarks>
/// <para>
/// A session without a forwarded agent gets no variable.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 6 and 7.2.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SshAgentEnvironmentSource : ISshSessionEnvironmentSource
{
	internal const string VARIABLE = "SSH_AUTH_SOCK";

	public ValueTask<IReadOnlyDictionary<string, string>> GetVariablesAsync(ISshServerSession session, CancellationToken cancellationToken = default)
	{
		IReadOnlyDictionary<string, string> variables = session.Channel.GetAgentAddress() is { } address
			? new Dictionary<string, string>(StringComparer.Ordinal) { [VARIABLE] = address }
			: ReadOnlyDictionary<string, string>.Empty;

		return ValueTask.FromResult(variables);
	}
}
