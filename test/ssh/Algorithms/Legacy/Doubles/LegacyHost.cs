// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH004 // The AES-GCM draft names are experimental.

using System.Numerics;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Legacy.Doubles;

/// <summary>Registrations with the legacy package.</summary>
internal static class LegacyHost
{
	public const string OWNER = "test";

	/// <summary>A host that added the legacy algorithms.</summary>
	public static ServiceProvider Create(Action<ISshAlgorithmsBuilder>? more = null)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope =>
		{
			scope.AddLegacyAlgorithms(OWNER);
			more?.Invoke(scope);
		});

		return services.BuildServiceProvider();
	}

	/// <summary>A host with every package and opt-in of ours that adds a cipher, a MAC or a key exchange method.</summary>
	public static ServiceProvider Everything() => Create(static scope => scope
		.AddCipher(OWNER, SshAesGcmCipher.Aes128)
		.AddCipher(OWNER, SshAesGcmCipher.Aes256)
		.AddCipher(OWNER, SshAesGcmCipher.Aes128PrivateName)
		.AddCipher(OWNER, SshAesGcmCipher.Aes256PrivateName)
		.AddKeyExchange(OWNER, new SshRsaKeyExchange()));

	public static ISshRegistry Registry(ServiceProvider provider) => provider.GetRequiredService<ISshRegistry>();

	public static SshPublicKey RsaPublicKey(int modulusBits)
	{
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(65537)
			.WriteMpint((BigInteger.One << (modulusBits - 1)) + 1)
			.ToArray();

		return new SshPublicKey { KeyType = "ssh-rsa", Blob = blob };
	}
}
