// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // The library applies strict key exchange itself; the mark is for its callers.
#pragma warning disable GBSSH010 // The transport applies the hooks; the mark is for those who implement them.

using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Protocol.Transport;

// What one side offers in its KEXINIT, and whose order of algorithms decides.
// Specification: RFC 4253 section 7.1; RFC 4462 section 5; RFC 8308 section 2.1; draft-ietf-sshm-strict-kex-03
// section 3; draft-bider-ssh-server-algs-00 sections 3, 4 and 7.
internal static class SshKexInitOffer
{
	private const int LONGEST_NAME = 64;

	/// <summary>Builds the offer; the markers of the first KEXINIT only when <paramref name="first"/>.</summary>
	public static SshKeyExchangeInit Create(SshTransportOptions options, ISshRandom random, bool first)
	{
		ISshRegistry registry = options.Registry;
		bool isServer = options is SshServerTransportOptions;
		SshKeyExchangeInit all = SshKeyExchangeInit.Create(registry, random);

		IReadOnlyList<string> markers = first && options.StrictKeyExchange ? SshStrictKeyExchange.Markers(isServer) : [];

		IReadOnlyList<string> indicators = first && options.ExtensionNegotiation ? [SshExtensionInfo.Indicator(isServer)] : [];

		return all with
		{
			ServerHostKeyAlgorithms = HostKeys(options, all.ServerHostKeyAlgorithms),
			KeyExchangeAlgorithms = [.. all.KeyExchangeAlgorithms, .. PreferenceIndicator(options), .. indicators, .. markers],
		};
	}

	// Copies, so that an extension cannot change what is negotiated.
	public static bool ServerOrderApplies(SshTransportOptions options, SshKeyExchangeInit client, SshKeyExchangeInit server) =>
		Preference(options)?.ServerOrderApplies([.. client.KeyExchangeAlgorithms], [.. server.KeyExchangeAlgorithms]) ?? false;

	private static ISshAlgorithmPreference? Preference(SshTransportOptions options) =>
		options.Extensions.OfType<ISshAlgorithmPreference>().SingleOrDefault();

	// The name an extension adds, which must not pass for a method, a marker or another indicator.
	private static IReadOnlyList<string> PreferenceIndicator(SshTransportOptions options)
	{
		if (Preference(options)?.GetIndicator(options is SshServerTransportOptions) is not { } name)
		{
			return [];
		}

		return name.Length is > 0 and <= LONGEST_NAME
			&& !name.AsSpan().ContainsAnyExceptInRange('!', '~')
			&& !name.Contains(',', StringComparison.Ordinal)
			&& !SshStrictKeyExchange.IsMarker(name)
			&& !SshExtensionInfo.IsIndicator(name)
			&& !options.Registry.KeyExchanges.TryGet(name, out _)
				? [name]
				: throw new SshException("The indicator of an algorithm preference is no name it may send.")
				{
					DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
				};
	}

	// RFC 4462 section 5: a client lists "null" last and only while a method can run with it; a server lists it only when
	// it has no host key, and then alone.
	private static List<string> HostKeys(SshTransportOptions options, IReadOnlyList<string> registered)
	{
		SshServerTransportOptions? server = options as SshServerTransportOptions;
		List<string> offer =
		[
			.. registered.Where(name => name != SshNegotiator.NULL_HOST_KEY
				&& (server is null || server.HostKeys.Any(signer => server.Signs(signer, name)))),
		];

		// Gap AUT-G22.
		if (server is not { HostKeys.Count: > 0 } && options.Registry.KeyExchanges.Any(SshNegotiator.RunsWithoutHostKey))
		{
			offer.Add(SshNegotiator.NULL_HOST_KEY);
		}

		return offer;
	}
}
