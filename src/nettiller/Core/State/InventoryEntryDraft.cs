// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The fields of one inventory file entry as the parsers read them, checked against the limits, until they are built into a <see cref="DeviceInventoryEntry"/>.
/// </summary>
/// <remarks>
/// A draft is the one place that turns what a file said into an entry, whichever the format: it enforces the length limit of a field, refuses an attribute without a usable name, and refuses an entry that could not become
/// a device target. Every refusal is an <see cref="InvalidDataException"/> with a fixed text from <see cref="FileDeviceInventorySource"/>; none quotes the file.
/// </remarks>
/// <param name="maxFieldChars">The most characters of a field.</param>
internal sealed class InventoryEntryDraft(int maxFieldChars)
{
	// The member names of the format, matched ignoring case; the JSON members and the CSV columns are these names.
	private static readonly FrozenDictionary<string, InventoryField> _fields = new Dictionary<string, InventoryField>
	{
		["name"] = InventoryField.Name,
		["host"] = InventoryField.Host,
		["port"] = InventoryField.Port,
		["devicetype"] = InventoryField.DeviceType,
		["credentialdomain"] = InventoryField.CredentialDomain,
		["devicekey"] = InventoryField.DeviceKey,
		["entersequence"] = InventoryField.EnterSequence,
		["attributes"] = InventoryField.Attributes,
	}.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, string> _attributes = new(StringComparer.Ordinal);

	private string? _name;

	private string? _host;

	private int? _port;

	private string? _deviceType;

	private string? _credentialDomain;

	private string? _deviceKey;

	private string? _enterSequence;

	/// <summary>Finds the field a member or column name stands for.</summary>
	/// <param name="name">The name as the file wrote it.</param>
	/// <param name="field">The field when the name is part of the format.</param>
	/// <returns><see langword="true"/> when <paramref name="name"/> is a member of the format, ignoring case.</returns>
	internal static bool TryFindField(string name, out InventoryField field) => _fields.TryGetValue(name, out field);

	/// <summary>Sets a text field.</summary>
	/// <param name="field">The field; <see cref="InventoryField.Port"/> and <see cref="InventoryField.Attributes"/> have their own methods.</param>
	/// <param name="value">The text, or <see langword="null"/> for none.</param>
	/// <exception cref="InvalidDataException">The text is longer than the limit.</exception>
	internal void SetText(InventoryField field, string? value)
	{
		ThrowIfTooLong(value);

		switch (field)
		{
			case InventoryField.Name:
				_name = value;
				break;
			case InventoryField.Host:
				_host = value;
				break;
			case InventoryField.DeviceType:
				_deviceType = value;
				break;
			case InventoryField.CredentialDomain:
				_credentialDomain = value;
				break;
			case InventoryField.EnterSequence:
				_enterSequence = value;
				break;
			default:
				_deviceKey = value;
				break;
		}
	}

	/// <summary>Sets the port.</summary>
	/// <param name="port">The port, or <see langword="null"/> for none; its range is checked by <see cref="Build"/>.</param>
	internal void SetPort(int? port) => _port = port;

	/// <summary>Adds an attribute.</summary>
	/// <param name="key">The name of the attribute.</param>
	/// <param name="value">The value of the attribute.</param>
	/// <exception cref="InvalidDataException">The key or the value is longer than the limit, or the key is empty or holds a control character.</exception>
	internal void AddAttribute(string key, string value)
	{
		ThrowIfTooLong(key);
		ThrowIfTooLong(value);
		ThrowIfNotAKey(key);

		_attributes[key] = value;
	}

	/// <summary>Checks the key of an attribute column before any row uses it.</summary>
	/// <param name="key">The key as the header wrote it.</param>
	/// <param name="maxFieldChars">The most characters of a field.</param>
	/// <exception cref="InvalidDataException">The key is longer than the limit, or it is empty or holds a control character; the rules are those of <see cref="AddAttribute"/>.</exception>
	internal static void ValidateAttributeKey(string key, int maxFieldChars)
	{
		ThrowIfTooLong(key, maxFieldChars);
		ThrowIfNotAKey(key);
	}

	/// <summary>Builds the entry.</summary>
	/// <returns>The entry; it can become a device target.</returns>
	/// <exception cref="InvalidDataException">A required field is missing or a field is not valid.</exception>
	internal DeviceInventoryEntry Build()
	{
		DeviceInventoryEntry entry = new()
		{
			Name = _name ?? string.Empty,
			Host = _host ?? string.Empty,
			Port = _port,
			DeviceType = _deviceType,
			CredentialDomain = _credentialDomain,
			DeviceKey = _deviceKey,
			EnterSequence = _enterSequence,
			Attributes = _attributes,
		};

		return entry.IsConvertible ? entry : throw new InvalidDataException(FileDeviceInventorySource.ENTRY_INVALID_MESSAGE);
	}

	private static void ThrowIfTooLong(string? value, int maxFieldChars)
	{
		if (value is not null && value.Length > maxFieldChars)
		{
			throw new InvalidDataException(FileDeviceInventorySource.FIELD_TOO_LONG_MESSAGE);
		}
	}

	private static void ThrowIfNotAKey(string key)
	{
		if (key.Length == 0 || key.Any(static character => char.IsControl(character)))
		{
			throw new InvalidDataException(FileDeviceInventorySource.ENTRY_INVALID_MESSAGE);
		}
	}

	private void ThrowIfTooLong(string? value) => ThrowIfTooLong(value, maxFieldChars);
}
