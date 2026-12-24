// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Fuzz;

/// <summary>What the valid inputs are made of: the registry with the built-in algorithms, keys and field encodings.</summary>
internal static class Seeds
{
	private static readonly ServiceProvider Provider = Build();

	public static ISshRegistry Registry { get; } = Provider.GetRequiredService<ISshRegistry>();

	public static SshRsaPrivateKey Rsa { get; } = new(RSA.Create(2048));

	public static SshEcdsaPrivateKey Ecdsa { get; } = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	/// <summary>Writes the fields of a message.</summary>
	/// <param name="fields">What writes them.</param>
	/// <returns>The bytes.</returns>
	public static byte[] Fields(Writing fields)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		fields(ref writer);

		return buffer.WrittenSpan.ToArray();
	}

	/// <summary>Joins parts.</summary>
	/// <param name="parts">The parts, in order.</param>
	/// <returns>The bytes.</returns>
	public static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

	public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

	private static ServiceProvider Build()
	{
		ServiceCollection services = new();
		services.AddSsh();

		return services.BuildServiceProvider();
	}

	internal delegate void Writing(ref SshDataWriter writer);
}
