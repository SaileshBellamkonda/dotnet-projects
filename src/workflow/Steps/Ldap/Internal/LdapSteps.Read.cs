// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <content>Search and read, and what every step judges first.</content>
internal sealed partial class LdapSteps
{
	// The most text of the values that one result holds
	private const int MAX_RESULT_LENGTH = 262_144;

	private const string ANY = "(objectClass=*)";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private DistinguishedName Within(string name)
	{
		if (options.AllowedBaseDns.Count == 0)
		{
			throw Refuse("Nothing is allowed until LdapStepOptions.AllowedBaseDns lists a tree.");
		}

		DistinguishedName parsed = DistinguishedName.Parse(name);
		return options.AllowedBaseDns.Any(allowed => parsed.IsWithin(DistinguishedName.Parse(allowed)))
			? parsed
			: throw Refuse("A distinguished name of the request lies outside AllowedBaseDns.");
	}

	private IList<string> Readable()
	{
		IList<string> readable = options.ReadableAttributes ?? [.. LdapAttributes.DefaultReadable];
		return readable.Count > 0 ? readable : throw Refuse("ReadableAttributes is empty, so nothing is read.");
	}

	private bool IsReadable(string description)
	{
		string name = LdapAttributes.BaseName(description);
		return LdapAttributes.IsName(name) && !LdapAttributes.IsSecret(name) && Readable().Contains(name, StringComparer.OrdinalIgnoreCase);
	}

	// What is asked of the server: the named attributes, or all readable ones
	private string[] Requested(IReadOnlyList<string>? names)
	{
		if (names is { Count: > 0 })
		{
			return names.All(name => name is not null && IsReadable(name))
				? [.. names]
				: throw Refuse("An attribute of the request is not in ReadableAttributes, or is never read.");
		}

		string[] readable = [.. Readable().Where(IsReadable)];
		return readable.Length > 0 ? readable : throw Refuse("ReadableAttributes holds no attribute that may be read.");
	}

	private async Task<LdapSearchResultV1> SearchAsync(LdapSearchRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		string baseDn = Within(request.BaseDn).ToString();
		string[] attributes = Requested(request.Attributes);
		(string filter, IReadOnlyList<string> named) = LdapFilter.Build(request.Filter, request.Values ?? []);

		// A filter tells what a value holds even when the value is not returned
		if (!named.All(IsReadable))
		{
			throw Refuse("The filter names an attribute that is not in ReadableAttributes, or is never read.");
		}

		if (!Enum.IsDefined(request.Scope))
		{
			throw Refuse("The scope is not one of a search.");
		}

		using Directory directory = await ConnectAsync(request.Connection, context, cancellationToken).ConfigureAwait(false);
		LdapReply reply = await directory.Session
			.SearchAsync(baseDn, request.Scope, filter, attributes, options.MaxResults, cancellationToken)
			.ConfigureAwait(false);
		if (reply.Code is not (LdapReply.SUCCESS or LdapReply.SIZE_LIMIT_EXCEEDED))
		{
			throw Refused(directory, "search", reply);
		}

		bool truncated = reply.Code == LdapReply.SIZE_LIMIT_EXCEEDED || reply.Entries.Count > options.MaxResults;
		long length = 0;
		List<LdapEntryV1> entries = [];
		foreach (LdapRecord record in reply.Entries.Take(options.MaxResults))
		{
			if (Convert(record, directory.Redact, ref length, ref truncated) is { } entry)
			{
				entries.Add(entry);
			}
		}

		return new LdapSearchResultV1(entries, truncated);
	}

	private async Task<LdapGetEntryResultV1> GetEntryAsync(LdapGetEntryRequestV1 request, StepRunContext? context, CancellationToken cancellationToken)
	{
		string dn = Within(request.Dn).ToString();
		string[] attributes = Requested(request.Attributes);

		using Directory directory = await ConnectAsync(request.Connection, context, cancellationToken).ConfigureAwait(false);
		LdapRecord? record = await ReadAsync(directory, dn, ANY, attributes, cancellationToken).ConfigureAwait(false);
		long length = 0;
		bool truncated = false;
		LdapEntryV1? entry = record is null ? null : Convert(record, directory.Redact, ref length, ref truncated);
		return new LdapGetEntryResultV1(entry is not null, entry, truncated);
	}

	// One entry; null when it is not there or does not match the filter
	private static async Task<LdapRecord?> ReadAsync(
		Directory directory, string dn, string filter, IReadOnlyList<string> attributes, CancellationToken cancellationToken)
	{
		LdapReply reply = await directory.Session
			.SearchAsync(dn, LdapSearchScopeV1.Base, filter, attributes, 1, cancellationToken)
			.ConfigureAwait(false);
		return reply.Code switch
		{
			LdapReply.SUCCESS => reply.Entries.Count > 0 ? reply.Entries[0] : null,
			LdapReply.NO_SUCH_OBJECT => null,
			_ => throw Refused(directory, "read the entry", reply),
		};
	}

	// What the server sends is judged again: it can send subtypes of an attribute, or an entry that was not asked for
	private LdapEntryV1? Convert(LdapRecord record, Func<string, string> redact, ref long length, ref bool truncated)
	{
		DistinguishedName dn;
		try
		{
			dn = Within(record.Dn);
		}
		catch (Exception exception) when (exception is FormatException or StepFailureException)
		{
			return null;
		}

		Dictionary<string, IReadOnlyList<string>> text = new(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, IReadOnlyList<string>> binary = new(StringComparer.OrdinalIgnoreCase);
		foreach ((string name, IReadOnlyList<byte[]> values) in record.Attributes)
		{
			if (!IsReadable(name))
			{
				continue;
			}

			List<string> words = [];
			List<string> bytes = [];
			foreach (byte[] value in values)
			{
				string? word = Text(value);
				string shown = word is null ? System.Convert.ToBase64String(value) : redact(word);
				length += shown.Length;
				if (length > MAX_RESULT_LENGTH)
				{
					truncated = true;
					break;
				}

				// Bytes that hold a secret are left out: there is no part of them to replace
				if (word is null && redact(Encoding.Latin1.GetString(value)) != Encoding.Latin1.GetString(value))
				{
					continue;
				}

				(word is null ? bytes : words).Add(shown);
			}

			if (words.Count > 0)
			{
				text[name] = words;
			}

			if (bytes.Count > 0)
			{
				binary[name] = bytes;
			}
		}

		return new LdapEntryV1(redact(dn.ToString()), text, binary);
	}

	// Null for what is no text
	private static string? Text(byte[] value)
	{
		try
		{
			string text = _utf8.GetString(value);
			return text.Any(static character => char.IsControl(character) && character is not ('\r' or '\n' or '\t')) ? null : text;
		}
		catch (DecoderFallbackException)
		{
			return null;
		}
	}
}
