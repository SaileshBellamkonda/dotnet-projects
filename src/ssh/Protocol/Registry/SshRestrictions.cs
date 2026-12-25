// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Registry;

/// <summary>The restrictions of one client or server as one: what any of them refuses is refused.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshRestrictions : ISshRestriction
{
	private readonly ISshRestriction[] _restrictions;

	private SshRestrictions(ISshRestriction[] restrictions) => _restrictions = restrictions;

	public string Name => string.Join(", ", _restrictions.Select(static restriction => restriction.Name));

	public bool AllowsUnknownHostKeys => Array.TrueForAll(_restrictions, static restriction => restriction.AllowsUnknownHostKeys);

	public bool AllowsCipherChange => Array.TrueForAll(_restrictions, static restriction => restriction.AllowsCipherChange);

	/// <summary>Gets the restrictions as one, or <see langword="null"/> when there is none.</summary>
	public static ISshRestriction? Of(IEnumerable<ISshRestriction> restrictions)
	{
		ISshRestriction[] all = [.. restrictions];

		return all.Length switch { 0 => null, 1 => all[0], _ => new SshRestrictions(all) };
	}

	public ISshKeyExchangeAlgorithm? Narrow(ISshKeyExchangeAlgorithm algorithm) =>
		Narrowed(algorithm, static (restriction, item) => restriction.Narrow(item));

	public ISshPublicKeyAlgorithm? Narrow(ISshPublicKeyAlgorithm algorithm) =>
		Narrowed(algorithm, static (restriction, item) => restriction.Narrow(item));

	public ISshCipherAlgorithm? Narrow(ISshCipherAlgorithm cipher) =>
		Narrowed(cipher, static (restriction, item) => restriction.Narrow(item));

	public ISshMacAlgorithm? Narrow(ISshMacAlgorithm mac) => Narrowed(mac, static (restriction, item) => restriction.Narrow(item));

	public ISshCompressionAlgorithm? Narrow(ISshCompressionAlgorithm compression) =>
		Narrowed(compression, static (restriction, item) => restriction.Narrow(item));

	public ISshKeyType? Narrow(ISshKeyType keyType) => Narrowed(keyType, static (restriction, item) => restriction.Narrow(item));

	public bool AllowsAuthenticationMethod(string name) =>
		Array.TrueForAll(_restrictions, restriction => restriction.AllowsAuthenticationMethod(name));

	private T? Narrowed<T>(T item, Func<ISshRestriction, T, T?> narrow)
		where T : class
	{
		T? narrowed = item;

		foreach (ISshRestriction restriction in _restrictions)
		{
			narrowed = narrowed is null ? null : narrow(restriction, narrowed);
		}

		return narrowed;
	}
}
