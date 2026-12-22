// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The members of an object in a store file. A member the format does not name is refused.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshStoreMembers
{
	public static Dictionary<string, JsonElement> Read(JsonElement element, params ReadOnlySpan<string> allowed)
	{
		if (element.ValueKind != JsonValueKind.Object)
		{
			throw new FormatException("is not a JSON object");
		}

		Dictionary<string, JsonElement> members = new(StringComparer.Ordinal);

		foreach (JsonProperty member in element.EnumerateObject())
		{
			if (!allowed.Contains(member.Name))
			{
				throw new FormatException("holds a member the format does not name");
			}

			members.Add(member.Name, member.Value);
		}

		return members;
	}

	public static JsonElement Required(Dictionary<string, JsonElement> members, string name) =>
		members.TryGetValue(name, out JsonElement value) ? value : throw new FormatException($"lacks '{name}'");

	/// <summary>Gets a required string.</summary>
	public static string Text(Dictionary<string, JsonElement> members, string name) =>
		Required(members, name).GetString() ?? throw new FormatException($"has no value for '{name}'");

	/// <summary>Gets the public key of the <c>key</c> member.</summary>
	public static SshPublicKey Key(Dictionary<string, JsonElement> members)
	{
		byte[] blob = Required(members, "key").GetBytesFromBase64();

		return SshKeyEncoding.ReadPublicKey(blob) ?? throw new FormatException("holds a key blob without a key type");
	}
}
