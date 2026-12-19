// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// What the connect step of a protocol learned about a server. Everything is bounded: a longer text is cut and further entries are dropped, and <see cref="Truncated"/> says so. It must hold no secret.
/// </summary>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class DeviceEndpointInfo
{
	private const int MAX_TEXT_LENGTH = 512;

	private const int MAX_CAPABILITIES = 512;

	private const int MAX_CAPABILITY_LENGTH = 256;

	private const int MAX_ATTRIBUTES = 64;

	private const int MAX_ATTRIBUTE_NAME_LENGTH = 64;

	private bool _identityCut;

	private bool _capabilitiesCut;

	private bool _attributesCut;

	/// <summary>Gets the text with which the server names itself, at most 512 characters, or <see langword="null"/>.</summary>
	public string? ServerIdentity
	{
		get;
		init => field = value is null ? null : Cut(value, MAX_TEXT_LENGTH, ref _identityCut);
	}

	/// <summary>Gets the names of the capabilities that were negotiated: at most 512 names of at most 256 characters. The names mean something to the package of the protocol only.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public IReadOnlyList<string> Capabilities
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_capabilitiesCut = value.Count > MAX_CAPABILITIES;
			string[] kept = new string[Math.Min(value.Count, MAX_CAPABILITIES)];
			for (int index = 0; index < kept.Length; index++)
			{
				kept[index] = Cut(value[index], MAX_CAPABILITY_LENGTH, ref _capabilitiesCut);
			}

			field = Array.AsReadOnly(kept);
		}
	} = [];

	/// <summary>Gets further facts by name: at most 64 entries, with names of at most 64 and values of at most 512 characters.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public IReadOnlyDictionary<string, string> Attributes
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_attributesCut = value.Count > MAX_ATTRIBUTES;
			Dictionary<string, string> kept = new(StringComparer.Ordinal);
			foreach (KeyValuePair<string, string> entry in value.Take(MAX_ATTRIBUTES))
			{
				kept[Cut(entry.Key, MAX_ATTRIBUTE_NAME_LENGTH, ref _attributesCut)] = Cut(entry.Value, MAX_TEXT_LENGTH, ref _attributesCut);
			}

			field = new ReadOnlyDictionary<string, string>(kept);
		}
	} = ReadOnlyDictionary<string, string>.Empty;

	/// <summary>Gets a value indicating whether something was cut or dropped to keep the bounds.</summary>
	public bool Truncated => _identityCut || _capabilitiesCut || _attributesCut;

	private static string Cut(string text, int length, ref bool cut)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (text.Length <= length)
		{
			return text;
		}

		cut = true;
		return text[..length];
	}
}
