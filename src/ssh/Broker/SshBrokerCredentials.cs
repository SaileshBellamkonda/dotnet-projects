// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Broker;

/// <summary>Tells the credentials of one resolved identity from those of another.</summary>
/// <remarks>
/// <para>
/// What counts is who is logged in where and with what: the host, port and user the resolver answered with, the host key
/// it requires, and every method with what the method says of its credential. A method that says nothing leaves the
/// identity unlike every other, itself included, because a secret behind the same instance can have changed. Nothing
/// here reads a secret or signs.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshBrokerCredentials
{
	/// <summary>Gets what tells the credentials, or <see langword="null"/> when they cannot be compared.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A method that cannot say leaves the identity unlike every other.")]
	public static byte[]? Of(SshConnectionIdentity identity)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);

		try
		{
			writer.WriteString(identity.HostName);
			writer.WriteUInt32((uint)identity.Port);
			writer.WriteString(identity.UserName);
			writer.WriteString(identity.ExpectedHostKey is { } key ? key.Blob.Span : default);

			foreach (ISshClientAuthenticationMethod method in identity.Credentials!.Methods)
			{
				if (method is not ISshComparableAuthenticationMethod comparable)
				{
					return null;
				}

				writer.WriteString(method.Name);
				writer.WriteString(comparable.CredentialIdentity.Span);
			}
		}
		catch (Exception)
		{
			return null;
		}

		return data.WrittenSpan.ToArray();
	}

	/// <summary>Gets whether both can be compared and are equal.</summary>
	public static bool Same(byte[]? one, byte[]? other) => one is not null && other is not null && one.AsSpan().SequenceEqual(other);
}
