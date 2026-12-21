// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Supplies the secret of RESTCONF that Core does not know: the form of the password of the domain in HTTP basic authentication (RFC 7617 section 2).
/// </summary>
/// <remarks>
/// <para>
/// The password, the token and the PEM texts of the credentials of a call are masked by Core. The options are read when <see cref="GetSecrets"/> is called and are not kept.
/// </para>
/// </remarks>
/// <param name="options">Reads the NetTiller options of the credential domain that the contributor was registered for.</param>
internal sealed class RestConfSecretsContributor(Func<NetTillerOptions> options) : ISecretsContributor
{
	/// <inheritdoc/>
	public IEnumerable<string?> GetSecrets()
	{
		NetTillerOptions current = options();
		return current.Username is { Length: > 0 } user && current.Password is { Length: > 0 } password
			? [Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"))]
			: [];
	}
}
