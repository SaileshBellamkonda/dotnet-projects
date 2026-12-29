// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>Gives the program of a session the name of its forwarded display.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SshX11EnvironmentSource : ISshSessionEnvironmentSource
{
	internal const string VARIABLE = "DISPLAY";

	public ValueTask<IReadOnlyDictionary<string, string>> GetVariablesAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyDictionary<string, string>>(
			SshX11ServerSession.DisplayOf(session.Channel) is { } display
				? new Dictionary<string, string>(StringComparer.Ordinal) { [VARIABLE] = display.Name }
				: ReadOnlyDictionary<string, string>.Empty);
}
