// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// An <see cref="IDeviceInventorySource"/> that lists the devices of one configuration section, which is an array of entries, bounded in size, and refused whole when anything in it is not valid.
/// </summary>
/// <remarks>
/// <para>
/// <b>Shape.</b> The section (<see cref="DeviceInventoryConfigurationOptions.SectionPath"/>, <c>NetTiller:Inventory</c> by default) is an array: its children are the entries, under the keys <c>0</c>, <c>1</c>, <c>2</c> and so on, and
/// they are listed in the order of their indexes. An entry has the members of <see cref="DeviceInventoryEntry"/> and nothing else, matched ignoring case, as the members of an inventory file: <c>Name</c> and <c>Host</c> are required,
/// <c>Port</c>, <c>DeviceType</c>, <c>CredentialDomain</c>, <c>DeviceKey</c> and <c>EnterSequence</c> (the characters, or <c>CR</c>, <c>LF</c> or <c>CRLF</c>: an environment variable cannot hold the characters) are optional texts, and <c>Attributes</c> is a section of text pairs. A configuration value is a text, so a port is written in digits only, without a sign or white
/// space; a member that holds no value (a <see langword="null"/> in a configuration file) is a member that is not there. A section that is not there, or that holds nothing, is an inventory without entries. The same section in a JSON
/// configuration file is <c>"NetTiller": { "Inventory": [ { "Name": "edge-1", "Host": "10.0.0.1", "Attributes": { "site": "ams" } } ] }</c>; in an environment variable it is <c>NetTiller__Inventory__0__Name</c>.
/// </para>
/// <para>
/// <b>No secrets.</b> Configuration providers often hold secrets (environment variables, user secrets, a vault), so an entry must never become a place for one: a member that is not part of the format (a <c>Password</c>, a <c>Token</c>,
/// a <c>PrivateKey</c>, anything else) refuses the whole inventory, and its value is never read. The credential domain is a name, and the credentials come from the <see cref="IDeviceCredentialProvider"/> of that domain.
/// <see cref="DeviceInventoryEntry.Attributes"/> are free text, as in an inventory file, and must not hold a secret either: the source does not look into them. A section, an entry or an attribute that is not of the shape above (a
/// text where an entry is expected, a member that has members of its own, an entry under a key that is not an index) is refused with the same fixed text.
/// </para>
/// <para>
/// <b>Limits and errors.</b> More than <see cref="DeviceInventoryConfigurationOptions.MaxEntries"/> entries, or a field longer than <see cref="DeviceInventoryConfigurationOptions.MaxFieldChars"/> characters, is refused, and every entry is
/// judged by the rules of an inventory file, so an entry that could not become a <see cref="DeviceTarget"/> is refused with the same text and a name that appears twice, ignoring case, too. The section is read and checked whole before the first entry
/// is returned, so a consumer never holds part of an inventory: a refusal is thrown from the first step of the enumeration, and nothing was yielded. Every refusal is an <see cref="InvalidDataException"/> with the fixed texts of
/// <see cref="FileDeviceInventorySource"/>, which speak of an inventory file whatever the source; none quotes the section, a key, a member name or a value, and no exception keeps an inner exception that could.
/// </para>
/// <para>
/// <b>Reload.</b> The section is read again on every call: a source keeps no copy of the configuration, so a value that a provider reloaded is picked up by the next listing, and a listing that was refused does not make the next one fail. A
/// listing is a snapshot taken when its enumeration starts, and a reload after that does not change it. A provider replaces its data in one step, but a listing reads many keys, so a reload that lands while the section is being read can give
/// a listing that mixes old and new values; the next listing is consistent. The source is safe for concurrent calls.
/// </para>
/// <para>
/// <b>Opt-in.</b> The source is not a default group: it needs the configuration of the host, so <c>AddNetTiller</c> and <c>RemoveDefaults</c> neither add nor remove it, and it is absent from the inventory source registry and from the
/// feature catalog until <see cref="NetTillerStateBuilderExtensions"/> adds it with <c>AddConfigurationInventorySource</c>. A host with a configuration at hand can also create the source itself and register the instance with <c>AddInventorySource</c>.
/// </para>
/// <para>
/// <b>Raw configuration.</b> The source takes the <see cref="IConfiguration"/> itself, which is an exception to the rule that a component reads options and never the raw configuration, because it needs the live section on every call (a bound options
/// object is a copy) and has to refuse the members that a binder would ignore; every entry still goes through the validation of an inventory file.
/// </para>
/// </remarks>
public sealed class ConfigurationDeviceInventorySource : IDeviceInventorySource
{
	private const int MIN_FIELD_CHARS = 16;

	private const int MAX_FIELD_CHARS = 65_536;

	private const int MAX_ENTRIES = 1_000_000;

	private readonly DeviceInventoryConfigurationOptions _options;

	private readonly InventoryLimits _limits;

	private readonly IConfigurationSection _section;

	/// <summary>Initializes a new instance of the <see cref="ConfigurationDeviceInventorySource"/> class.</summary>
	/// <param name="configuration">The configuration that holds the section; it is read on every listing, so it may reload.</param>
	/// <param name="options">The section, the name of the source and its limits.</param>
	/// <exception cref="ArgumentNullException"><paramref name="configuration"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The section path is blank or the name of the source is not valid; the messages do not quote them.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A limit is outside its range (see <see cref="DeviceInventoryConfigurationOptions"/>).</exception>
	/// <remarks>Nothing is read yet: the section is looked at when a listing starts, so it may be added to the configuration after the source.</remarks>
	public ConfigurationDeviceInventorySource(IConfiguration configuration, DeviceInventoryConfigurationOptions options)
	{
		ArgumentNullException.ThrowIfNull(configuration);

		Validate(options);

		_options = options;
		_limits = new InventoryLimits(options.MaxEntries, options.MaxFieldChars);
		_section = configuration.GetSection(options.SectionPath);
	}

	/// <inheritdoc/>
	public string Name => _options.Name;

	/// <inheritdoc/>
	/// <exception cref="InvalidDataException">The section is over a limit or is not valid; the message is fixed text. Nothing was yielded.</exception>
	public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		List<DeviceInventoryEntry> entries = Read(cancellationToken);
		foreach (DeviceInventoryEntry entry in entries)
		{
			cancellationToken.ThrowIfCancellationRequested();

			yield return entry;
		}
	}

	/// <summary>Checks the options of a source, so that the verb that registers a source refuses them when it is called and not when the container creates the source.</summary>
	/// <param name="options">The options.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The section path is blank or the name of the source is not valid.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A limit is outside its range.</exception>
	internal static void Validate(DeviceInventoryConfigurationOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		ArgumentException.ThrowIfNullOrWhiteSpace(options.SectionPath, nameof(options));
		if (!FeatureNames.IsValidName(options.Name))
		{
			throw new ArgumentException("The name of an inventory source has 1 to 64 letters, digits, dots, hyphens or underscores.", nameof(options));
		}

		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxEntries, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxEntries, MAX_ENTRIES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxFieldChars, MIN_FIELD_CHARS, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxFieldChars, MAX_FIELD_CHARS, nameof(options));
	}

	private static InvalidDataException WrongShape() => new(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);

	// An array index of a configuration: digits only, so that "-1", "edge-1" and an empty key are not entries.
	private static bool IsIndex(string key) => int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out _);

	private static string? ReadText(IConfigurationSection member) => member.GetChildren().Any() ? throw WrongShape() : member.Value;

	private static int? ReadPort(IConfigurationSection member)
	{
		string? text = ReadText(member);
		if (text is null)
		{
			return null;
		}

		return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int port) ? port : throw new InvalidDataException(FileDeviceInventorySource.ENTRY_INVALID_MESSAGE);
	}

	private static void ReadAttributes(IConfigurationSection member, InventoryEntryDraft draft)
	{
		if (!string.IsNullOrEmpty(member.Value))
		{
			throw WrongShape();
		}

		foreach (IConfigurationSection attribute in member.GetChildren())
		{
			if (attribute.Value is not { } value || attribute.GetChildren().Any())
			{
				throw WrongShape();
			}

			draft.AddAttribute(attribute.Key, value);
		}
	}

	private List<DeviceInventoryEntry> Read(CancellationToken cancellationToken)
	{
		if (!string.IsNullOrEmpty(_section.Value))
		{
			throw WrongShape();
		}

		IConfigurationSection[] children = [.. _section.GetChildren()];
		if (children.Length > _limits.MaxEntries)
		{
			throw new InvalidDataException(FileDeviceInventorySource.TOO_MANY_ENTRIES_MESSAGE);
		}

		InventoryEntries entries = new();
		foreach (IConfigurationSection child in children)
		{
			cancellationToken.ThrowIfCancellationRequested();

			entries.Add(ReadEntry(child));
		}

		return entries.Entries;
	}

	private DeviceInventoryEntry ReadEntry(IConfigurationSection entry)
	{
		// The key is judged before the value is read, so a member that was put at the top of the section (a secret, say) is refused without its value being looked at.
		if (!IsIndex(entry.Key) || !string.IsNullOrEmpty(entry.Value))
		{
			throw WrongShape();
		}

		InventoryEntryDraft draft = new(_limits.MaxFieldChars);
		foreach (IConfigurationSection member in entry.GetChildren())
		{
			// Only the name of the member is looked at until it is known to be part of the format: the value of any other member, a secret among them, is never read.
			if (!InventoryEntryDraft.TryFindField(member.Key, out InventoryField field))
			{
				throw WrongShape();
			}

			switch (field)
			{
				case InventoryField.Port:
					draft.SetPort(ReadPort(member));
					break;
				case InventoryField.Attributes:
					ReadAttributes(member, draft);
					break;
				default:
					draft.SetText(field, ReadText(member));
					break;
			}
		}

		return draft.Build();
	}
}
